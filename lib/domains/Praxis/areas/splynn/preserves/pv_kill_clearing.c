/* /domains/Praxis/areas/splynn/preserves/pv_kill_clearing.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Kill Clearing");
    set_long(
        "A wide clearing of trampled grass where hunts end. Dark stains soak the "
        "ground and a raised stone platform stands at one side for those who like "
        "to watch.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_heart_path",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_river_crossing",
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_beast_den",
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_hive_edge"
    ]));
    set_items(([
        "platform" : "A raised stone platform with a carved seat at the top.",
        "stains" : "Old and new stains, layered over each other."
    ]));
    set_smell("default", "Blood and crushed grass.");
}

void reset() {
    ::reset();
    if(!present("preserve beast", this_object()) && random(10) < 6)
        clone_object(MON + "preserve_beast")->move(this_object());
    if(!present("splugorth minion", this_object()) && random(10) < 3)
        clone_object(MON + "splugorth_minion")->move(this_object());
}
