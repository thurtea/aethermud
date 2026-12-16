/* /domains/Praxis/areas/splynn/preserves/pv_broken_snare.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Broken Snare");
    set_long(
        "A hunter's snare hangs from a bent sapling, its wire cut clean through. "
        "The ground below is scuffed where something fought free.\n");
    set_exits(([
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_outer_trail2",
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_mud_wallow"
    ]));
    set_items(([
        "snare" : "A wire snare, cut with a very sharp edge or tooth."
    ]));
}

void reset() {
    ::reset();
}
