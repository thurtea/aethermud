/* /domains/Praxis/areas/splynn/preserves/pv_heart_path.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Path to the Heart");
    set_long(
        "The trail widens into a well-used path paved in places with flat stones. "
        "Someone maintains this route, and the stones are scored by claws and "
        "boots alike.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_nomad_trail",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_kill_clearing",
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_insect_mound"
    ]));
    set_items(([
        "stones" : "Flat paving stones set into the earth, newer than anything else around."
    ]));
}

void reset() {
    ::reset();
    if(!present("preserve beast", this_object()) && random(10) < 5)
        clone_object(MON + "preserve_beast")->move(this_object());
}
