/* /cmds/creator/_skillrequests.c
   Staff view of the pending skill-request queue (SKILL_REQUEST_D).
   Syntax: skillrequests              -- list pending requests, oldest first
           skillrequests clear <name> -- remove one player's request
   Approve a request by taking it from a wizard mailbox ('take request',
   then 'approve slip') or with rp_skill_tool.  Added 2026-11-13. */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

int cmd_skillrequests(string str) {
    string *names;
    string who;
    mapping req;
    int i, age;

    if(str && sscanf(str, "clear %s", who) == 1) {
        who = lower_case(who);
        if(!SKILL_REQUEST_D->get_request(who)) {
            write("No pending request from " + capitalize(who) + ".\n");
            return 1;
        }
        SKILL_REQUEST_D->clear_request(who);
        write("Cleared the request from " + capitalize(who) + ".\n");
        return 1;
    }
    names = (string *)SKILL_REQUEST_D->query_request_names();
    if(!sizeof(names)) {
        write("No pending skill requests.\n");
        return 1;
    }
    write("=== Pending Skill Requests (" + sizeof(names) + ") ===\n");
    for(i = 0; i < sizeof(names); i++) {
        req = (mapping)SKILL_REQUEST_D->get_request(names[i]);
        if(!req) continue;
        age = (time() - (int)req["time"]) / 60;
        write(sprintf("  %d. %-16s %-30s %d min ago\n", i + 1,
            capitalize(names[i]), (string)req["text"], age));
    }
    write("Approve via a wizard mailbox ('take request', 'approve slip') or "
          "rp_skill_tool.\n'skillrequests clear <name>' removes one.\n");
    return 1;
}

void help() {
    write("Syntax: skillrequests\n        skillrequests clear <name>\n\n"
        "Lists players' pending skill requests (saved across reboots).\n");
}
