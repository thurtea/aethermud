/* /domains/newcamelot/areas/lakeway_north_bank.c
   Track along the north bank of the lake, the land way between the shore and the far bank.
   lakeway-20261127 (owner decision 2026-11-28): the far bank gets a land way back, as forest_lake_far_shore.c does. */

#include <std.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("Track along the North Bank");
    set_long(
        "A narrow track winds through reeds and tussock grass along the\n"
        "north edge of the lake. Southwest it drops back to the muddy\n"
        "shore; southeast it reaches the willows of the far bank."
    );
    set_exits( ([
        "southwest" : "/domains/newcamelot/areas/lakeway_shore",
        "southeast" : "/domains/newcamelot/areas/lakeway_far_shore"
    ]) );
    set_listen("default",
        "Reeds rustling. Water lapping against the bank below.");
    set_smell("default",
        "Wet grass and reeds.");
    set_items( ([
        "track" : "A narrow track, trodden down through the reeds.",
        "lake" : "The lake lies flat and grey to the south.",
        "reeds" : "Reeds and tussock grass on both sides of the track."
    ]) );
}
