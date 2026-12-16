/* /domains/Praxis/areas/splynn/preserves/pv_fern_hollow.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Fern Hollow");
    set_long(
        "A shallow hollow choked with feathery ferns that curl away from your "
        "hand. Under them the ground is soft and pocked with prints.\n");
    set_exits(([
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_outer_trail1",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_game_track"
    ]));
    set_items(([
        "ferns" : "The fronds curl back from touch, then slowly reach toward you again.",
        "prints" : "Three-toed prints, deep and recent."
    ]));
    set_smell("default", "Wet greenery.");
}

void reset() {
    ::reset();
}
