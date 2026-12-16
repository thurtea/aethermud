/* /domains/Praxis/areas/splynn/preserves/pv_stalker_ridge.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Stalker's Ridge");
    set_long(
        "A low ridge of rock rises above the trees, giving a view west over the "
        "deeper Preserves. It is also a perfect place to watch the trail below.\n");
    set_exits(([
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_deep_trail2",
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_bone_thicket",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_nomad_ashes"
    ]));
    set_items(([
        "view" : "Green canopy stretches west to a smudge of smoke near a tall spire."
    ]));
    set_listen("default", "Wind over the ridge.");
}

void reset() {
    ::reset();
    if(!present("jungle stalker", this_object()) && random(10) < 6)
        clone_object(MON + "jungle_stalker")->move(this_object());
}
