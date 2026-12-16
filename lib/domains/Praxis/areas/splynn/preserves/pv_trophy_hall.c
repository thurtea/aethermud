/* /domains/Praxis/areas/splynn/preserves/pv_trophy_hall.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 1);
    set_short("The Preserves: Trophy Hall");
    set_long(
        "Mounted heads of creatures from a hundred worlds line the walls of this "
        "hall. Brass plates under each trophy name the hunter, never the prey.\n");
    set_exits(([
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_hunting_lodge",
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_watch_spire"
    ]));
    set_items(([
        "trophies" : "Heads with horns, tusks, eyestalks and feathers. Some of them look almost human.",
        "plates" : "Brass plates naming hunters of the Splugorth court."
    ]));
    set_smell("default", "Preserving oils.");
}

void reset() {
    ::reset();
}
