/* /domains/Praxis/areas/splynn/preserves/pv_outer_trail2.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Bending Trail");
    set_long(
        "The trail bends around a stand of spiral trees whose trunks twist in "
        "perfect geometric turns. A broken spear shaft lies half buried at the "
        "bend.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_outer_trail1",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_spiral_grove",
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_game_track",
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_broken_snare"
    ]));
    set_items(([
        "spear" : "A snapped spear shaft. Whoever carried it did not come back for it."
    ]));
}

void reset() {
    ::reset();
}
