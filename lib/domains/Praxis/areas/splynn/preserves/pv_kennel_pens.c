/* /domains/Praxis/areas/splynn/preserves/pv_kennel_pens.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Kennel Pens");
    set_long(
        "Rows of iron pens stand behind the lodge, most of them empty and open. "
        "Whatever was kept here was let loose into the Preserves.\n");
    set_exits(([
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_hunting_lodge"
    ]));
    set_items(([
        "pens" : "Heavy iron cages. The doors hang open and the floors are scratched deep."
    ]));
    set_smell("default", "Old straw and musk.");
    set_listen("default", "Chains clinking in the wind.");
}

void reset() {
    ::reset();
    if(!present("hound demon", this_object()) && random(10) < 6)
        clone_object(MON + "hound_demon")->move(this_object());
}
