/* /domains/Praxis/areas/splynn/preserves/pv_nomad_ashes.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Nomad Camp Ashes");
    set_long(
        "Cold ashes mark a camp where a band of nomads stopped for a night. "
        "Lean-tos of woven branches still stand, though their owners are long "
        "gone.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_stalker_ridge",
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_nomad_trail"
    ]));
    set_items(([
        "ashes" : "A fire pit, cold for days.",
        "lean-tos" : "Shelters of woven branches, built quickly by people used to moving."
    ]));
    set_smell("default", "Old smoke.");
}

void reset() {
    ::reset();
    if(!present("d-bee wanderer", this_object()) && random(10) < 5)
        clone_object(MON + "d_bee_wanderer")->move(this_object());
}
