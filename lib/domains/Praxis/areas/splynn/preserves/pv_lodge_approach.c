/* /domains/Praxis/areas/splynn/preserves/pv_lodge_approach.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Lodge Approach");
    set_long(
        "The path climbs toward a dark stone lodge built for hunters far larger "
        "than humans. Carved posts along the path bear the mark of Lord "
        "Splynncryth.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_river_crossing",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_hunting_lodge",
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_watch_spire"
    ]));
    set_items(([
        "posts" : "Tall posts carved with the many-eyed mark of Lord Splynncryth.",
        "lodge" : "A long building of black stone with doors three times your height."
    ]));
    set_listen("default", "Voices in languages you do not know, from the lodge.");
}

void reset() {
    ::reset();
    if(!present("splugorth minion", this_object()) && random(10) < 6)
        clone_object(MON + "splugorth_minion")->move(this_object());
}
