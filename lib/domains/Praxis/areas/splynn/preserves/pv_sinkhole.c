/* /domains/Praxis/areas/splynn/preserves/pv_sinkhole.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Sinkhole");
    set_long(
        "The ground here has collapsed into a wide sinkhole ringed with roots. "
        "Bones and broken gear lie at the bottom, out of easy reach.\n");
    set_exits(([
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_deep_trail2",
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_hollow_log",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_rift_scar"
    ]));
    set_items(([
        "sinkhole" : "A steep drop into darkness. You can see a rusted rifle down there.",
        "roots" : "Roots hang into the hole like ropes, though not ones you would trust."
    ]));
    set_smell("default", "Damp earth.");
    set_listen("default", "Dripping water far below.");
}

void reset() {
    ::reset();
}
