/* /domains/Praxis/areas/splynn/preserves/pv_spiral_grove.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Spiral Grove");
    set_long(
        "Bone-white trees grow here in a ring of perfect spirals, all turning the "
        "same way. In the centre of the ring nothing grows at all.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_outer_trail2",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_deep_trail1"
    ]));
    set_items(([
        "trees" : "Each trunk turns exactly three times before it branches.",
        "ring" : "Bare earth in the middle of the ring, as if the trees keep it clear."
    ]));
    set_smell("default", "Sap, sweet and sharp.");
    set_listen("default", "The trees creak in a wind you cannot feel.");
}

void reset() {
    ::reset();
}
