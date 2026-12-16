/* /cmds/mortal/_studio.c
   studiostaff-20261126. Staff only. The daemon returns the text; this command
   does not decide rank and does not eval anything.
     studio login          one-time code, shown once
     studio requests       approved requests for this character
     studio apply <id>     run one approved request, re-checked in game */
#include <std.h>

inherit DAEMON;

#define STUDIO_D "/daemon/studio_d"

void help();

int cmd_studio(string str) {
    string sub, arg;

    if(!str || !strlen(str)) {
        help();
        return 1;
    }
    if(sscanf(str, "%s %s", sub, arg) != 2) {
        sub = str;
        arg = "";
    }
    if(sub == "login" && !strlen(arg)) {
        write((string)STUDIO_D->cmd_login(this_player()) + "\n");
        return 1;
    }
    if(sub == "requests" && !strlen(arg)) {
        write((string)STUDIO_D->cmd_requests(this_player()) + "\n");
        return 1;
    }
    if(sub == "apply" && strlen(arg)) {
        write((string)STUDIO_D->cmd_apply(this_player(), arg) + "\n");
        return 1;
    }
    help();
    return 1;
}

void help() {
    write("Syntax: studio login\n"
          "        studio requests\n"
          "        studio apply <id>\n\n"
          "Staff only. studio login prints a short-lived single-use code\n"
          "for AetherMUD Studio. The game stores only a hash of it.\n"
          "studio apply runs one request an admin has approved, and only\n"
          "if your current rank still allows it.\n");
}
