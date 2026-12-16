/* /domains/Praxis/areas/splynn/preserves/pv_nomad_trail.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Nomad Trail");
    set_long(
        "A faint footpath crosses the main trail here, marked by small piles of "
        "stones at knee height. The nomads who live in the Preserves leave these "
        "signs for each other.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_deep_trail2",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_heart_path",
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_nomad_ashes",
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_rift_scar"
    ]));
    set_items(([
        "stones" : "Small stacked cairns. One points north toward the old camp."
    ]));
}

void reset() {
    ::reset();
    if(!present("d-bee wanderer", this_object()) && random(10) < 4)
        clone_object(MON + "d_bee_wanderer")->move(this_object());
}
