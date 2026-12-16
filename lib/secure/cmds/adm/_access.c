/*    /secure/cmds/adm/_access.c
 *    grant-20261128 (owner decision 2026-11-28): the Nightmare access grant under its own name, admin only.
 *    'grant' for an admin is the title command (secure/cmds/adm/_grant.c), and secure/cmds/creator/ is on the
 *    path of admins only (std/living.c:114-120), so the access grant in secure/cmds/creator/_grant.c could not be
 *    typed by anyone. Same rules as that command (lines 15-38): access is read, write or all; the file must be
 *    under /domains/<d>/ or /realms/<name>/; the grant is kept by <that root>/adm/access.
 *    Syntax: access <read|write|all> to <who> on <file or directory>
 */

#include <std.h>

inherit DAEMON;

void help();

int cmd_access(string str) {
    string *tmp;
    string type, file, who, path;

    if(!admin_wizp(this_player())) return 0;
    if(!str || sscanf(str, "%s to %s on %s", type, who, file) != 3) {
        help();
        return 1;
    }
    type = lower_case(type);
    who = lower_case(who);
    if(type != "read" && type != "write" && type != "all") {
        help();
        return 1;
    }
    file = absolute_path((string)this_player()->query_cwd(), file);
    if(sizeof(tmp = explode(file, "/")) < 2 ||
       (tmp[0] != "domains" && tmp[0] != "realms")) {
        write("Access can only be granted below /domains/<domain>/ or /realms/<name>/.\n");
        return 1;
    }
    path = "/" + tmp[0] + "/" + tmp[1] + "/";
    if(file_size(path) != -2) {
        write(path + " does not exist.\n");
        return 1;
    }
    if(file_size(path + "adm") != -2) mkdir(path + "adm");
    if(!file_exists(path + "adm/access.c"))
        write_file(path + "adm/access.c", "#include <std.h>\n\ninherit ACCESS;\n");
    if(file_size(file) == -2 && file[strlen(file)-1] != '/') file = file + "/";
    if(type == "read" || type == "all") {
        if(!((int)call_other(path + "adm/access", "grant_access", "read", file, who))) {
            write("Read access grant failed.\n");
            return 1;
        }
    }
    if(type == "write" || type == "all") {
        if(!((int)call_other(path + "adm/access", "grant_access", "write", file, who))) {
            write("Write access grant failed.\n");
            return 1;
        }
    }
    message("system", capitalize(type) + " access granted to " + who + " on " + file + ".",
      this_player());
    log_file("adm/access", (string)this_player()->query_name() + " granted " + type + " to " + who +
      " on " + file + " " + ctime(time()) + "\n");
    return 1;
}

void help() {
    message("help", "Syntax: access <read|write|all> to <who> on <file or directory>\n\n"
      "Admin only. Gives a wizard read or write access to a file or directory below\n"
      "/domains/<domain>/ or /realms/<name>/. The grant is kept by that domain's or\n"
      "realm's adm/access object. Example: access write to tdom on /domains/Praxis", this_player());
}
