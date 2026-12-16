/* /cmds/mortal/_verbose.c
   Verbose mode: full room descriptions (the counterpart of 'brief').
   Syntax: verbose          -- switch to verbose mode
           verbose status   -- show current state
   Added 2026-11-13 to match original RiftsMUD brief/verbose commands. */

#include <std.h>

inherit DAEMON;

int cmd_verbose(string str) {
    object player;

    player = this_player();
    if(!player) return 0;

    if(str && lower_case(str) == "status") {
        write("Verbose mode is " +
            ((int)player->query_verbose() ? "on" : "off") + ".\n");
        return 1;
    }
    if(str && sizeof(str) && lower_case(str) != "on") {
        write("Syntax: verbose [status]\n");
        return 1;
    }
    if((int)player->query_verbose()) {
        write("Verbose mode is already on.\n");
        return 1;
    }
    player->set_brief();          /* set_brief() toggles the mode */
    player->setenv("brief_mode", "0");
    write("Verbose mode on.\n");
    return 1;
}

void help() {
    write("Syntax: verbose [status]\n\n"
        "Shows full room descriptions when you move. Use 'brief' to see\n"
        "only the room name and exits.\n\nSEE ALSO: brief\n");
}
