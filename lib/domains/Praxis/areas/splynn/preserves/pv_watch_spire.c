/* /domains/Praxis/areas/splynn/preserves/pv_watch_spire.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Watch Spire");
    set_long(
        "A narrow spire of black stone rises beside the lodge, its top lost in "
        "leaves. Slits in the walls look out over the whole hunting ground.\n");
    set_exits(([
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_lodge_approach",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_trophy_hall"
    ]));
    set_items(([
        "slits" : "Narrow windows. From up here every trail is visible."
    ]));
    set_listen("default", "Wind whistling through the slits.");
}

void reset() {
    ::reset();
    if(!present("splugorth minion", this_object()) && random(10) < 5)
        clone_object(MON + "splugorth_minion")->move(this_object());
}
