/* /domains/Praxis/areas/splynn/preserves/pv_hunting_lodge.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 1);
    set_short("The Preserves: Splugorth Hunting Lodge");
    set_long(
        "The great hall of the hunting lodge is cold and echoing, its floor of "
        "polished black stone. Hunting parties of Lord Splynncryth's court rest "
        "here between kills.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_lodge_approach",
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_trophy_hall",
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_kennel_pens"
    ]));
    set_items(([
        "hall" : "Long tables of black stone, built for hands far larger than yours.",
        "floor" : "Polished black stone that reflects the torchlight."
    ]));
    set_smell("default", "Smoke and roasting meat.");
    set_listen("default", "The crackle of a great hearth.");
}

void reset() {
    ::reset();
    if(!present("splugorth minion", this_object()) && random(10) < 8)
        clone_object(MON + "splugorth_minion")->move(this_object());
}
