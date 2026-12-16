#include <std.h>
#include <rooms.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 1);
    set_property("indoors", 1);
    set_short("Abandoned rogue safehouse");
    set_long(
        "What looks like a worn shack opens into reinforced walls and iron\n"
        "bracing. The old pre-Rifts rogue guild abandoned this outlands nest\n"
        "after the Rifts. Stairs descend to their old war room.");
    /* fixes-20261201 (owner decisions W1 and W2, 2026-12-01): the only exit, out to /domains/Jungle/Outlands/hideout,
       led nowhere (no such domain); it is now down to rogue_hall, whose up exit leads here. */
    set_exits( ([
        "down" : "/domains/Praxis/rogue_hall"
    ]) );
}

void init() {
    ::init();
    add_action("go_down", "down");
}

int go_down(string str) {
    this_player()->move("/domains/Praxis/rogue_hall");
    write("You descend into the rogue war room.\n");
    return 1;
}
