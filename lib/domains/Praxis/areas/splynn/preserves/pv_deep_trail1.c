/* /domains/Praxis/areas/splynn/preserves/pv_deep_trail1.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Deep Trail");
    set_long(
        "Past the spiral grove the canopy closes overhead and the light turns "
        "green and dim. The trail is narrower here, and the undergrowth presses "
        "in from both sides.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_spiral_grove",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_deep_trail2",
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_bone_thicket",
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_hollow_log"
    ]));
    set_items(([
        "canopy" : "Leaves the size of shields, layered so thick that little light gets through."
    ]));
    set_smell("default", "Damp rot.");
}

void reset() {
    ::reset();
    if(!present("preserve beast", this_object()) && random(10) < 5)
        clone_object(MON + "preserve_beast")->move(this_object());
}
