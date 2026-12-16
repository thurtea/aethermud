/* /domains/Praxis/areas/splynn/preserves/pv_trailhead.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Hunter's Trailhead");
    set_long(
        "A trampled clearing just inside the containment barrier, where hunting "
        "parties gather before they go west. Stakes driven into the ground still "
        "hold scraps of torn tarp, and the trail into the alien forest is wide "
        "and churned.\n");
    set_exits(([
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_outer_trail1",
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_barrier_n",
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_barrier_s",
        "east" : "/domains/Praxis/areas/splynn/splynn_preserves"
    ]));
    set_items(([
        "stakes" : "Iron stakes, bent by something heavy that pulled hard against them.",
        "trail" : "A wide trail of churned mud leading west into the forest."
    ]));
    set_smell("default", "Mud and spent e-clip ozone.");
}

void reset() {
    ::reset();
}
