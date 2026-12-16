/* /domains/Praxis/areas/splynn/preserves/pv_barrier_s.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Southern Barrier Line");
    set_long(
        "Scorched earth runs along the southern barrier in a neat strip. "
        "Something large tested the wall here recently and left a smear of dark "
        "blood on empty air.\n");
    set_exits(([
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_trailhead"
    ]));
    set_items(([
        "blood" : "Dark blood hanging in the air, stuck to nothing you can see."
    ]));
    set_smell("default", "Burnt earth and blood.");
    set_listen("default", "The barrier crackles now and then.");
}

void reset() {
    ::reset();
    if(!present("hound demon", this_object()) && random(10) < 4)
        clone_object(MON + "hound_demon")->move(this_object());
}
