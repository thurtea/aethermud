/* /domains/Praxis/areas/splynn/preserves/pv_rift_scar.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Rift Scar");
    set_long(
        "The air above a scorched circle of ground shimmers where a rift once "
        "opened. Plants at the edge of the circle grow in colours that hurt to "
        "look at.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_sinkhole",
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_nomad_trail",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_insect_mound"
    ]));
    set_items(([
        "circle" : "A ring of burnt ground, perfectly round.",
        "plants" : "Leaves in colours with no names, still glowing faintly."
    ]));
    set_smell("default", "Ozone and something sweet.");
    set_listen("default", "A faint, high whine.");
}

void reset() {
    ::reset();
    if(!present("hound demon", this_object()) && random(10) < 5)
        clone_object(MON + "hound_demon")->move(this_object());
}
