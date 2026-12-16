/* /cmds/mortal/_prowl.c
   prowl-20261127 (owner request 2026-11-27). Syntax: prowl | prowl on | prowl off
   Toggles prowling. std/user.c move_player() rolls the Prowl skill on each move while it is on. */

#include <std.h>

inherit DAEMON;

int cmd_prowl(string str) {
    object tp;
    int on;

    tp = this_player();
    if((int)tp->query_skill("prowl") <= 0) {
        write("You do not have the Prowl skill.");
        return 1;
    }
    on = (int)tp->query_property("prowling");
    if(str) str = lower_case(str);
    if(!str || str == "") str = on ? "off" : "on";
    if(str == "on") {
        if(on) write("You are already prowling.");
        else {
            tp->set_property("prowling", 1);
            write("You start prowling.");
        }
        return 1;
    }
    if(str == "off") {
        if(!on) write("You are not prowling.");
        else {
            tp->remove_property("prowling");
            write("You stop prowling.");
        }
        return 1;
    }
    write("Syntax: prowl [on|off]");
    return 1;
}

void help() {
    write("Syntax: prowl\n        prowl on\n        prowl off\n\n"
        "Turns prowling on or off. While you prowl, each time you leave a room your\n"
        "Prowl skill is rolled. On a success the room you left does not see you go.\n"
        "On a failure you are seen leaving as usual. Arriving is not affected.\n"
        "See also: sneak, roll\n");
}
