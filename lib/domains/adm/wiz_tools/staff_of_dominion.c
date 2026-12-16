// /domains/adm/wiz_tools/staff_of_dominion.c
// Staff of Dominion -- Domain Wizard tool for AetherMUD
// Menu-driven domain management for domain-level staff.

#include <std.h>
#include <security.h>
#include <dirs.h>
#include <daemons.h>

inherit OBJECT;

static private string pending_action;
static private string pending_sub;

void do_list_domains();
void show_apprentice_menu();
void handle_apprentice_choice(string str);
void list_queue(string which);
void read_submission(string id);
void after_apprentice_action();
void get_apprentice_id(string id);
void get_reject_reason(string reason);
void get_apprentice_player(string pname);
void show_shop_menu();
void handle_shop_choice(string str);
void get_shop_id(string id);
void get_shop_owner(string who);

/* Re-checked at EVERY privileged step, not just when the menu opens:
   the CURRENT rank of the person typing, and that they still hold this
   tool. A demotion, or handing the tool on, ends further actions. */
private int tool_auth_ok() {
    object tp;

    tp = this_player();
    if(!tp || environment(this_object()) != tp || !(admin_wizp(tp) || domain_wizp(tp))) {
        if(tp) message("info", "The staff no longer responds to you.", tp);
        return 0;
    }
    return 1;
}

void create() {
    ::create();
    set_name("staff of dominion");
    set_id( ({ "staff", "staff of dominion", "dominion staff" }) );
    set_short("a staff of dominion");
    set_long(
        "A gleaming crystalline staff pulsing with territorial authority.\n"
        "It grants its wielder power over the domains of the world.\n"
        "For Domain and Admin wizards. Type: dominate");
    set_mass(500);
    set_value(0);
    set_property("no_drop", 1);
    set_property("no_give", 1);
    set_invis(1);
}

mixed *query_auto_load() {
    return ({ base_name(this_object()), ({}) });
}

void init() {
    ::init();
    if(environment(this_object()) != this_player()) return;
    add_action("cmd_use_staff", "dominate");
}

private void show_menu() {
    write("\n=== Staff of Dominion ===");
    write(" 1. Create new domain directory");
    write(" 2. Assign domain to coding wizard");
    write(" 3. List all domains");
    write(" 4. Set domain description");
    write(" 5. Teleport to domain start room");
    write(" 6. Grant building access to player");
    write(" 7. Revoke building access");
    write(" 8. List players in domain");
    write(" 9. Reset all rooms in domain");
    write("10. Apprentice submissions...");
    write("11. Vendor stalls...");
    write(" 0. Exit");
    write("Choice: ");
}

int cmd_use_staff(string str) {
    if(!admin_wizp(this_player()) && !domain_wizp(this_player())) {
        write("The staff refuses to respond to you.\n");
        return 1;
    }
    pending_action = "";
    pending_sub = "";
    show_menu();
    input_to("handle_choice");
    return 1;
}

void handle_choice(string str) {
    int choice;
    if(!tool_auth_ok()) return;
    if(!str || !sizeof(str)) { write("Invalid choice.\n"); show_menu(); input_to("handle_choice"); return; }
    choice = to_int(str);
    switch(choice) {
    case 0: write("Staff of Dominion closed."); return;
    case 1: pending_action = "mkdomain"; write("Domain name: "); input_to("get_domain"); return;
    case 2: pending_action = "assign"; write("Domain name: "); input_to("get_domain"); return;
    case 3: do_list_domains(); return;
    case 4: pending_action = "setdesc"; write("Domain name: "); input_to("get_domain"); return;
    case 5: pending_action = "goto"; write("Domain name: "); input_to("get_domain"); return;
    case 6: pending_action = "grant"; write("Player name: "); input_to("get_player"); return;
    case 7: pending_action = "revoke"; write("Player name: "); input_to("get_player"); return;
    case 8: pending_action = "listplay"; write("Domain name: "); input_to("get_domain"); return;
    case 9: pending_action = "reset"; write("Domain name: "); input_to("get_domain"); return;
    case 10:
        show_apprentice_menu();
        input_to("handle_apprentice_choice");
        return;
    case 11:
        show_shop_menu();
        input_to("handle_shop_choice");
        return;
    default:
        write("Invalid option.\n");
        show_menu();
        input_to("handle_choice");
    }
}

void get_domain(string name) {
    if(!tool_auth_ok()) return;
    if(!name || !sizeof(name)) { write("Cancelled.\n"); return; }
    pending_sub = lower_case(name);
    switch(pending_action) {
    case "mkdomain":
        if(file_size("/domains/" + pending_sub) == -2) {
            write("Domain already exists.\n"); return;
        }
        mkdir("/domains/" + pending_sub);
        mkdir("/domains/" + pending_sub + "/rooms");
        mkdir("/domains/" + pending_sub + "/monsters");
        mkdir("/domains/" + pending_sub + "/obj");
        write("Domain /domains/" + pending_sub + "/ created with rooms/, monsters/, obj/.");
        break;
    case "assign":
        write("Wizard to assign as owner: ");
        input_to("do_assign");
        return;
    case "setdesc":
        write("Description: ");
        input_to("do_setdesc");
        return;
    case "goto":
        {
            string start = "/domains/" + pending_sub + "/room/start";
            if(file_size(start + ".c") > 0) this_player()->move_player(start);
            else { write("No start room found for that domain."); }
        }
        break;
    case "listplay":
        {
            object *all, *here;
            int i;
            string dom_path;
            dom_path = "/domains/" + pending_sub;
            all = users();
            here = ({});
            for(i = 0; i < sizeof(all); i++) {
                string env;
                env = file_name(environment(all[i]));
                if(env && strsrch(env, dom_path) != -1) here += ({ all[i] });
            }
            if(!sizeof(here)) write("No players in domain " + pending_sub + ".");
            else {
                write("Players in " + pending_sub + ":");
                for(i = 0; i < sizeof(here); i++)
                    write(" " + (string)here[i]->query_cap_name());
            }
        }
        break;
    case "reset":
        {
            string *try_dirs;
            string *files;
            string rdir;
            string base;
            object ob;
            int i;
            int j;
            int cnt;

            try_dirs = ({
                "/domains/" + pending_sub + "/rooms",
                "/domains/" + pending_sub + "/room",
                "/domains/" + pending_sub + "/areas"
            });
            cnt = 0;
            for(i = 0; i < sizeof(try_dirs); i++) {
                rdir = try_dirs[i];
                if(file_size(rdir) != -2) continue;
                files = get_dir(rdir + "/");
                if(!files || !sizeof(files)) continue;
                for(j = 0; j < sizeof(files); j++) {
                    if(sizeof(files[j]) < 3) continue;
                    if(files[j][sizeof(files[j])-2..] != ".c") continue;
                    base = rdir + "/" + files[j][0..sizeof(files[j])-3];
                    ob = find_object(base);
                    if(ob) { ob->reset(); cnt++; }
                }
            }
            write("Reset " + cnt + " loaded room(s) in " + pending_sub + ".");
        }
        break;
    }
}

void get_player(string pname) {
    object ob;
    if(!tool_auth_ok()) return;
    if(!pname || !sizeof(pname)) { write("Cancelled.\n"); return; }
    pending_sub = lower_case(pname);
    ob = find_player(pending_sub);
    switch(pending_action) {
    case "grant":
        write("Domain to grant access to: ");
        input_to("do_grant");
        return;
    case "revoke":
        write("Domain to revoke: ");
        input_to("do_revoke");
        return;
    }
}

void do_assign(string wiz) {
    if(!tool_auth_ok()) return;
    if(!wiz || !sizeof(wiz)) { write("Cancelled.\n"); return; }
    write("Domain " + pending_sub + " assigned to " + capitalize(wiz) + ".");
    write("(Note: update /secure/daemon/master.c domain list manually.)");
    catch(log_file("/log/adm/domain_log", this_player()->query_name() +
        " assigned domain " + pending_sub + " to " + wiz + ": " +
        ctime(time()) + "\n"));
}

void do_setdesc(string desc) {
    if(!tool_auth_ok()) return;
    if(!desc || !sizeof(desc)) { write("Cancelled.\n"); return; }
    write_file("/domains/" + pending_sub + "/.desc", desc + "\n");
    write("Description set for domain " + pending_sub + ".");
}

void do_grant(string domain) {
    if(!tool_auth_ok()) return;
    if(!domain || !sizeof(domain)) { write("Cancelled.\n"); return; }
    write("Access granted: " + capitalize(pending_sub) + " -> /domains/" + lower_case(domain) + "/");
    write("(Manually update master.c valid_write for full effect.)");
    catch(log_file("/log/adm/domain_log", this_player()->query_name() +
        " granted " + pending_sub + " access to " + domain + ": " +
        ctime(time()) + "\n"));
}

void do_revoke(string domain) {
    if(!tool_auth_ok()) return;
    if(!domain || !sizeof(domain)) { write("Cancelled.\n"); return; }
    write("Access revoked: " + capitalize(pending_sub) + " from /domains/" + lower_case(domain) + "/");
    catch(log_file("/log/adm/domain_log", this_player()->query_name() +
        " revoked " + pending_sub + " from " + domain + ": " +
        ctime(time()) + "\n"));
}

void do_list_domains() {
    string *doms;
    doms = get_dir("/domains/");
    if(!doms || !sizeof(doms)) { write("No domains found."); }
    else {
        write("=== Domains ===");
        write(implode(sort_array(doms, 1), "\n "));
    }
    show_menu();
    input_to("handle_choice");
}

void show_apprentice_menu() {
    write("\n=== Apprentice Submissions ===");
    write(" 1. List domain review queue");
    write(" 2. List coding queue");
    write(" 3. Read submission");
    write(" 4. Approve submission");
    write(" 5. Reject submission");
    write(" 6. Forward to coding");
    write(" 7. Accept coding build as-is");
    write(" 8. Mark apprentice ready for setrole");
    write(" 0. Back");
    write("Choice: ");
}

void after_apprentice_action() {
    show_apprentice_menu();
    input_to("handle_apprentice_choice");
}

void list_queue(string which) {
    string *ids;
    mapping sub;
    int i;

    if(which == "coding")
        ids = (string *)APPRENTICE_D->list_coding_queue();
    else
        ids = (string *)APPRENTICE_D->list_domain_queue();
    if(!ids || !sizeof(ids)) {
        write("Queue empty.\n");
        return;
    }
    write("=== " + capitalize(which) + " queue ===\n");
    for(i = 0; i < sizeof(ids); i++) {
        sub = (mapping)APPRENTICE_D->get_submission(ids[i]);
        if(!sub) continue;
        write(ids[i] + " [" + sub["track"] + "] " +
              capitalize(sub["author"]) + " - " + sub["title"] + "\n");
    }
}

void read_submission(string id) {
    mapping sub;

    sub = (mapping)APPRENTICE_D->get_submission(id);
    if(!sub) {
        write("No such submission.\n");
        return;
    }
    write((string)APPRENTICE_D->format_submission(sub));
}

void handle_apprentice_choice(string str) {
    int choice;

    if(!tool_auth_ok()) return;
    if(!str || !sizeof(str)) {
        write("Invalid choice.\n");
        after_apprentice_action();
        return;
    }
    choice = to_int(str);
    switch(choice) {
    case 0:
        show_menu();
        input_to("handle_choice");
        return;
    case 1:
        list_queue("domain");
        after_apprentice_action();
        return;
    case 2:
        list_queue("coding");
        after_apprentice_action();
        return;
    case 3:
        pending_action = "ap_read";
        write("Submission id: ");
        input_to("get_apprentice_id");
        return;
    case 4:
        pending_action = "ap_approve";
        write("Submission id: ");
        input_to("get_apprentice_id");
        return;
    case 5:
        pending_action = "ap_reject";
        write("Submission id: ");
        input_to("get_apprentice_id");
        return;
    case 6:
        pending_action = "ap_forward";
        write("Submission id: ");
        input_to("get_apprentice_id");
        return;
    case 7:
        pending_action = "ap_accept";
        write("Submission id (coding track): ");
        input_to("get_apprentice_id");
        return;
    case 8:
        pending_action = "ap_ready";
        write("Apprentice player name: ");
        input_to("get_apprentice_player");
        return;
    default:
        write("Invalid option.\n");
        after_apprentice_action();
    }
}

void get_apprentice_id(string id) {
    string who;

    if(!tool_auth_ok()) return;
    if(!id || !sizeof(id)) {
        write("Cancelled.\n");
        after_apprentice_action();
        return;
    }
    id = replace_string(id, " ", "");
    who = (string)this_player()->query_name();
    switch(pending_action) {
    case "ap_read":
        read_submission(id);
        break;
    case "ap_approve":
        if((int)APPRENTICE_D->domain_approve(id, who))
            write("Approved.\n");
        else
            write("Could not approve (wrong id or status).\n");
        break;
    case "ap_reject":
        pending_sub = id;
        write("Reject reason: ");
        input_to("get_reject_reason");
        return;
    case "ap_forward":
        if((int)APPRENTICE_D->domain_forward_coding(id, who))
            write("Forwarded to coding queue.\n");
        else
            write("Could not forward.\n");
        break;
    case "ap_accept":
        if((int)APPRENTICE_D->domain_accept_as_is(id, who))
            write("Accepted as-is; apprentice marked ready for setrole.\n");
        else
            write("Could not accept (must be coding track in review/queue).\n");
        break;
    }
    after_apprentice_action();
}

void get_reject_reason(string reason) {
    string who;

    if(!tool_auth_ok()) return;
    who = (string)this_player()->query_name();
    if(!reason || !sizeof(reason)) reason = "No reason given.";
    if((int)APPRENTICE_D->domain_reject(pending_sub, who, reason))
        write("Rejected.\n");
    else
        write("Could not reject.\n");
    after_apprentice_action();
}

void get_apprentice_player(string pname) {
    string who;

    if(!tool_auth_ok()) return;
    if(!pname || !sizeof(pname)) {
        write("Cancelled.\n");
        after_apprentice_action();
        return;
    }
    pname = lower_case(pname);
    who = (string)this_player()->query_name();
    if((int)APPRENTICE_D->mark_ready_for_setrole(pname, who))
        write(capitalize(pname) + " marked ready for setrole.\n");
    else
        write("Failed.\n");
    after_apprentice_action();
}

/* ---- Vendor stalls (see /daemon/shop_d.c, help stall) ---- */

void show_shop_menu() {
    write("\n=== Vendor Stalls ===");
    write(" 1. List all stalls");
    write(" 2. Create a stall in THIS room");
    write(" 3. Assign a stall owner");
    write(" 4. Remove a stall owner");
    write(" 0. Back");
    write("Choice: ");
}

void handle_shop_choice(string str) {
    string *ids;
    mapping s;
    int i;

    if(!tool_auth_ok()) return;
    switch(to_int(str)) {
    case 0:
        show_menu();
        input_to("handle_choice");
        return;
    case 1:
        ids = (string *)SHOP_D->query_shop_ids();
        if(!sizeof(ids)) write("No stalls exist.\n");
        for(i = 0; i < sizeof(ids); i++) {
            s = (mapping)SHOP_D->query_shop(ids[i]);
            write(sprintf("%-16s owner=%-10s %s bal=%d room=%s\n", ids[i],
              s["owner"] == "" ? "(none)" : s["owner"],
              s["open"] ? "open" : "closed", s["balance"], s["room"]));
        }
        break;
    case 2:
        pending_action = "shop_create";
        write("New stall id (letters/digits, e.g. praxis_stall_1): ");
        input_to("get_shop_id");
        return;
    case 3:
        pending_action = "shop_assign";
        write("Stall id: ");
        input_to("get_shop_id");
        return;
    case 4:
        pending_action = "shop_clear";
        write("Stall id: ");
        input_to("get_shop_id");
        return;
    default:
        write("Invalid option.\n");
    }
    show_shop_menu();
    input_to("handle_shop_choice");
}

void get_shop_id(string id) {
    string err, room;

    if(!tool_auth_ok()) return;
    if(!id || !sizeof(id)) {
        write("Cancelled.\n");
        show_shop_menu();
        input_to("handle_shop_choice");
        return;
    }
    pending_sub = lower_case(id);
    if(pending_action == "shop_create") {
        room = base_name(environment(this_player()));
        err = (string)SHOP_D->create_shop(pending_sub, room,
          capitalize(pending_sub) + " Stall", "A vendor stall.", this_player());
        write(err == "" ? "Stall " + pending_sub + " created in " + room +
          ". Next: assign an owner.\n" : err + "\n");
    } else if(pending_action == "shop_assign") {
        write("Owner (player name): ");
        input_to("get_shop_owner");
        return;
    } else if(pending_action == "shop_clear") {
        err = (string)SHOP_D->assign_owner(pending_sub, "none", this_player());
        write(err == "" ? "Owner removed.\n" : err + "\n");
    }
    show_shop_menu();
    input_to("handle_shop_choice");
}

void get_shop_owner(string who) {
    string err;

    if(!tool_auth_ok()) return;
    if(!who || !sizeof(who)) {
        write("Cancelled.\n");
    } else {
        err = (string)SHOP_D->assign_owner(pending_sub, who, this_player());
        write(err == "" ? "Owner set to " + capitalize(who) + ".\n" : err + "\n");
    }
    show_shop_menu();
    input_to("handle_shop_choice");
}
