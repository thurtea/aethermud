/* /domains/Praxis/areas/splynn/preserves/pv_hive_edge.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Edge of the Hive");
    set_long(
        "Resin walls grow out of the forest floor in curving sheets, the outer "
        "edge of a Xiticix hive. Something has cut the nearest wall open with a "
        "heavy blade.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_insect_mound",
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_kill_clearing"
    ]));
    set_items(([
        "walls" : "Curved sheets of hard resin, taller than a house."
    ]));
    set_smell("default", "Acid and resin.");
    set_listen("default", "A rising clatter of mandibles.");
}

void reset() {
    ::reset();
    if(!present("xiticix warrior", this_object()) && random(10) < 8)
        clone_object(MON + "xiticix_warrior")->move(this_object());
}
