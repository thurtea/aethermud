/* /domains/Praxis/death/recovery_room.c */
/* AetherMUD - where a fallen character lies while /daemon/death_d runs the
   recovery scene (death-20261122). No exits: the daemon moves the character
   back out when the scene ends. init() resumes an interrupted scene. */

#include <std.h>

inherit ROOM;

void create() {
    room::create();
    set_properties(([ "light" : 1, "indoors" : 1, "no magic" : 1, "no attack" : 1,
                      "no teleport" : 1 ]));
    set_short("Darkness");
    set_long(
        "There is nothing here but darkness and the slow return of feeling.\n");
}

void init() {
    ::init();
    if(userp(this_player()))
        catch("/daemon/death_d"->resume(this_player()));
}
