// /cmds/adm/_warmboot.c
// Bulk file reload for admin wizards (no driver restart).
// Notifies online admins, ensures runtime dirs, rehashes commands.

#include <std.h>
#include <dirs.h>
#include <daemons.h>

inherit DAEMON;

static string *collect_c_files(string dir, int depth);
static int skip_reload(string file);
static int reload_one(string file, int verbose);
static int *reload_dir(string dir, int verbose, int loaded_only);
static void do_warmboot_quick();
static void do_warmboot_loaded();
static void do_warmboot_std();
static void do_warmboot_domain(string domain);
static void do_warmboot_all();
static void ensure_runtime_dirs();
static void notify_admins(string msg);
static void finish_report(string mode, string who, int reloaded, int errors);
static void rehash_commands();
static void reset_tally();

/* Per-run tally. Warmboot never reloads its own file while running: doing
   so destructed this command mid-run, so this_player()->query_cap_name()
   in the report returned 0 and lower_case() failed before the summary and
   log line were written. */
static string *__Failed;
static string *__Skipped;

int cmd_warmboot(string str) {
    if(!archp(this_player())) {
        notify_fail("You don't have access to warmboot.\n");
        return 0;
    }
    if(!str || str == "") {
        do_warmboot_quick();
        return 1;
    }
    str = lower_case(str);
    if(str == "all") {
        write("Reload ALL domains, daemons, cmds, std, and obj files?\n"
              "Connected players are NOT reloaded. Confirm (yes/no): ");
        input_to("confirm_all");
        return 1;
    }
    if(str == "loaded") {
        do_warmboot_loaded();
        return 1;
    }
    if(str == "std") {
        write("Reload every /std/ blueprint? Connected players keep old\n"
              "inherited code until relog. Confirm (yes/no): ");
        input_to("confirm_std");
        return 1;
    }
    do_warmboot_domain(str);
    return 1;
}

void confirm_all(string answer) {
    if(!answer || lower_case(answer) != "yes") {
        write("Warmboot aborted.\n");
        return;
    }
    do_warmboot_all();
}

void confirm_std(string answer) {
    if(!answer || lower_case(answer) != "yes") {
        write("Warmboot aborted.\n");
        return;
    }
    do_warmboot_std();
}

static void notify_admins(string msg) {
    object *all;
    object ob;
    int i;

    all = users();
    for(i = 0; i < sizeof(all); i++) {
        ob = all[i];
        if(!ob || !archp(ob))
            continue;
        tell_object(ob, "%^BOLD%^%^CYAN%^[Warmboot] " + msg + "%^RESET%^\n");
    }
}

static void ensure_runtime_dirs() {
    string *dirs;
    int i;

    dirs = ({
        "/secure/save",
        "/secure/save/users",
        "/secure/save/apprentice",
        "/secure/save/apprentice/submissions",
        "/secure/save/apprentice/players",
        "/secure/save/skill_requests",
        "/secure/save/skill_grants",
        "/daemon/save",
        "/log",
        "/log/adm",
        "/log/errors",
        "/realms"
    });
    for(i = 0; i < sizeof(dirs); i++) {
        if(file_size(dirs[i]) != -2)
            mkdir(dirs[i]);
    }
}

static void rehash_commands() {
    catch(CMD_D->rehash( ({
        DIR_MORTAL_CMDS,
        DIR_SECURE_MORTAL_CMDS,
        DIR_CREATOR_CMDS,
        DIR_SECURE_CREATOR_CMDS,
        DIR_CLASS_CMDS,
        DIR_SYSTEM_CMDS,
        DIR_ADMIN_CMDS,
        DIR_SECURE_ADMIN_CMDS,
        DIR_AMBASSADOR_CMDS,
        DIR_SECURE_AMBASSADOR_CMDS,
        DIR_HM_CMDS,
        DIR_QCS_CMDS
    }) ));
}

static void reset_tally() {
    __Failed = ({});
    __Skipped = ({});
}

static void finish_report(string mode, string who, int reloaded, int errors) {
    string summary;
    int i;

    if(!who) who = "Someone";
    if(!__Failed) __Failed = ({});
    if(!__Skipped) __Skipped = ({});
    summary = who + " finished warmboot " + mode + ": " + reloaded +
              " reloaded, " + errors + " failed" +
              (sizeof(__Skipped) ? (", " + sizeof(__Skipped) + " skipped") : "") +
              (errors ? " (COMPLETED WITH ERRORS)" : "") + ".";
    write(summary + "\n");
    if(errors) {
        write("Failed to reload:\n");
        for(i = 0; i < sizeof(__Failed); i++)
            write("  " + __Failed[i] + "\n");
    }
    for(i = 0; i < sizeof(__Skipped); i++)
        write("Skipped: " + __Skipped[i] + "\n");
    write("Not refreshed by warmboot: objects already compiled from a changed\n"
          "file they inherit (connected players, spawned NPC clones, loaded\n"
          "rooms inheriting /std/), the master object, and simul-efuns.\n"
          "Those need relog/respawn or a full ./mud.sh stop && start.\n");
    notify_admins(summary);
    catch(log_file("adm/warmboot",
        ctime(time()) + " " + lower_case(who) + " " + mode +
        " reloaded=" + reloaded + " failed=" + errors +
        " skipped=" + sizeof(__Skipped) +
        (sizeof(__Failed) ? " failed_files=" + implode(__Failed, ",") : "") +
        "\n"));
}

static int skip_reload(string file) {
    if(!file || file == "") return 1;
    if(file == base_name(this_object())) return 1;
    if(file == "/secure/daemon/master") return 1;
    if(strlen(file) > 18 && file[0..17] == "/secure/save/users") return 1;
    return 0;
}

static void do_warmboot_quick() {
    int reloaded;
    int errors;
    int *counts;
    string *dirs;
    int i;
    string who;

    who = (string)this_player()->query_cap_name();
    reset_tally();
    ensure_runtime_dirs();
    notify_admins(who + " started warmboot (quick).");
    reloaded = 0;
    errors = 0;
    write("Warmboot: ensuring dirs, reloading daemons/cmds/obj/adm tools...\n");

    dirs = ({
        "/daemon", "/secure/daemon",
        "/cmds", "/secure/cmds",
        "/obj",
        "/domains/adm"
    });
    for(i = 0; i < sizeof(dirs); i++) {
        counts = reload_dir(dirs[i], 0, 0);
        reloaded += counts[0];
        errors += counts[1];
    }
    rehash_commands();
    finish_report("quick", who, reloaded, errors);
    write("See: warmboot loaded | warmboot std | warmboot all | warmboot <domain>\n");
}

static void do_warmboot_loaded() {
    object *obs;
    mapping seen;
    string bn;
    int reloaded;
    int errors;
    int i;
    string who;

    who = (string)this_player()->query_cap_name();
    reset_tally();
    ensure_runtime_dirs();
    notify_admins(who + " started warmboot (loaded).");
    reloaded = 0;
    errors = 0;
    seen = ([]);
    obs = objects();
    write("Warmboot loaded: recompiling unique loaded programs...\n");

    for(i = 0; i < sizeof(obs); i++) {
        if(!obs[i] || userp(obs[i])) continue;
        bn = base_name(obs[i]);
        if(seen[bn]) continue;
        seen[bn] = 1;
        if(bn == base_name(this_object())) {
            __Skipped += ({ bn + " (this command, running)" });
            continue;
        }
        if(skip_reload(bn)) continue;
        switch(reload_one(bn, 0)) {
        case 1:  reloaded++; break;
        case 0:  errors++; break;
        }
    }
    rehash_commands();
    finish_report("loaded", who, reloaded, errors);
}

static void do_warmboot_std() {
    int *counts;
    string who;

    who = (string)this_player()->query_cap_name();
    reset_tally();
    ensure_runtime_dirs();
    notify_admins(who + " started warmboot (std).");
    write("Warmboot std: reloading /std/ blueprints...\n");
    counts = reload_dir("/std", 1, 0);
    rehash_commands();
    finish_report("std", who, counts[0], counts[1]);
    write("Note: online players keep old behavior until relog.\n"
          "Use ./mud.sh stop && ./mud.sh start for full std/ reload.\n");
}

static void do_warmboot_domain(string domain) {
    string dir;
    string *try_dirs;
    int *counts;
    int i;
    string who;

    who = (string)this_player()->query_cap_name();
    reset_tally();
    ensure_runtime_dirs();
    try_dirs = ({
        "/domains/" + domain,
        "/domains/" + capitalize(domain),
        "/domains/" + lower_case(domain)
    });
    dir = 0;
    for(i = 0; i < sizeof(try_dirs); i++) {
        if(file_size(try_dirs[i]) == -2) {
            dir = try_dirs[i];
            break;
        }
    }
    if(!dir) {
        write("Domain '" + domain + "' not found under /domains/.\n");
        return;
    }

    notify_admins(who + " started warmboot (domain " + domain + ").");
    write("Warmboot: reloading domain " + domain + "...\n");
    counts = reload_dir(dir, 1, 0);
    rehash_commands();
    finish_report("domain:" + domain, who, counts[0], counts[1]);
}

static void do_warmboot_all() {
    string *domains;
    string *dirs;
    string ddir;
    int reloaded;
    int errors;
    int *counts;
    int i;
    string who;

    who = (string)this_player()->query_cap_name();
    reset_tally();
    ensure_runtime_dirs();
    notify_admins(who + " started warmboot (all).");
    reloaded = 0;
    errors = 0;
    write("Warmboot all: beginning full reload...\n");

    domains = get_dir("/domains/");
    if(!domains) domains = ({});
    for(i = 0; i < sizeof(domains); i++) {
        ddir = "/domains/" + domains[i];
        if(file_size(ddir) != -2) continue;
        write("  Domain: " + domains[i] + "\n");
        counts = reload_dir(ddir, 1, 0);
        reloaded += counts[0];
        errors += counts[1];
    }

    dirs = ({
        "/daemon", "/secure/daemon",
        "/cmds", "/secure/cmds",
        "/std", "/obj"
    });
    for(i = 0; i < sizeof(dirs); i++) {
        write("  Tree: " + dirs[i] + "\n");
        counts = reload_dir(dirs[i], 1, 0);
        reloaded += counts[0];
        errors += counts[1];
    }

    rehash_commands();
    finish_report("all", who, reloaded, errors);
    write("Player bodies and master.c were not touched. Driver restart\n"
          "is still required for simul-efun or master.c changes.\n");
}

static int *reload_dir(string dir, int verbose, int loaded_only) {
    string *files;
    int reloaded;
    int errors;
    int i;

    reloaded = 0;
    errors = 0;
    if(file_size(dir) != -2) return ({ 0, 0 });

    files = collect_c_files(dir, 0);
    for(i = 0; i < sizeof(files); i++) {
        if(files[i] == base_name(this_object())) {
            __Skipped += ({ files[i] + " (this command, running)" });
            continue;
        }
        if(skip_reload(files[i])) continue;
        if(loaded_only && !find_object(files[i])) continue;
        switch(reload_one(files[i], verbose)) {
        case 1:  reloaded++; break;
        case 0:  errors++; break;
        }
    }
    return ({ reloaded, errors });
}

static string *collect_c_files(string dir, int depth) {
    string *entries;
    string *result;
    int i;
    string entry;
    string fullpath;

    if(depth > 8) return ({});
    entries = get_dir(dir + "/");
    if(!entries) return ({});
    result = ({});
    for(i = 0; i < sizeof(entries); i++) {
        entry = entries[i];
        fullpath = dir + "/" + entry;
        if(file_size(fullpath) == -2) {
            result += collect_c_files(fullpath, depth + 1);
        } else if(strlen(entry) > 2 &&
                  entry[strlen(entry)-2..strlen(entry)-1] == ".c") {
            result += ({ fullpath[0..strlen(fullpath)-3] });
        }
    }
    return result;
}

/* 1 = reloaded, 0 = failed (recorded), -1 = not reloadable (skipped). */
static int reload_one(string file, int verbose) {
    object ob;
    string err;

    if(skip_reload(file)) return -1;
    ob = find_object(file);
    if(ob && ob == master()) return -1;
    if(file_size(file + ".c") < 0) {
        __Skipped += ({ file + " (no .c file)" });
        return -1;
    }
    if(ob) {
        err = catch(destruct(ob));
        if(err || ob) {
            write("  ERROR: " + file + ": could not destruct old copy\n");
            __Failed += ({ file });
            return 0;
        }
    }
    err = catch(call_other(file, "???"));
    if(err) {
        write("  ERROR: " + file + ": " + err + "\n");
        __Failed += ({ file });
        return 0;
    }
    if(verbose) write("  OK: " + file + "\n");
    return 1;
}

void help() {
    write(
        "Syntax: warmboot\n"
        "        warmboot loaded\n"
        "        warmboot std\n"
        "        warmboot <domain>\n"
        "        warmboot all\n\n"
        "  warmboot           Ensure runtime save/log dirs, reload /daemon/,\n"
        "                     /secure/daemon/, /cmds/, /secure/cmds/, /obj/,\n"
        "                     and /domains/adm/, then rehash commands.\n"
        "                     Notifies online admins when done.\n"
        "  warmboot loaded    Reload every unique non-player program currently\n"
        "                     loaded in memory (rooms, NPC clones, etc.).\n"
        "  warmboot std       Reload all /std/ blueprints (confirm).\n"
        "  warmboot <domain>  Reload all files under /domains/<domain>/.\n"
        "  warmboot all       Full reload: all domains + daemon/cmd/std/obj.\n\n"
        "Does not reload player save files or disconnect anyone.\n"
        "Never reloads itself while running (reported as skipped).\n"
        "Reports every file that failed; a run with failures says so.\n"
        "Driver restart (mud.sh stop/start) still required for master.c\n"
        "and simul-efun changes, and is the only way to refresh online\n"
        "player inherited code after /std/ edits.\n\n"
        "See also: update\n"
    );
}
