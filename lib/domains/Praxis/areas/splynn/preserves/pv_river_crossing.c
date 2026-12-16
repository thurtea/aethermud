/* /domains/Praxis/areas/splynn/preserves/pv_river_crossing.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: River Crossing");
    set_long(
        "A slow brown river cuts across the path, crossed by a line of flat "
        "stepping stones. Long shapes move under the surface.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_kill_clearing",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_lodge_approach"
    ]));
    set_items(([
        "river" : "Brown water, slow and deep.",
        "stepping stones" : "Flat stones, slick with weed. One rocks underfoot."
    ]));
    set_smell("default", "River weed.");
    set_listen("default", "Water lapping at the stones.");
}

void reset() {
    ::reset();
}
