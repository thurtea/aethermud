/* /domains/Praxis/areas/splynn/preserves/pv_beast_den.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Beast Den");
    set_long(
        "A cave mouth opens under an overhang of rock, and the ground before it "
        "is littered with gnawed bones. The air from inside is warm.\n");
    set_exits(([
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_kill_clearing"
    ]));
    set_items(([
        "cave" : "The cave goes back further than your light reaches.",
        "bones" : "Gnawed clean, some of them recently."
    ]));
    set_smell("default", "Hot animal breath.");
    set_listen("default", "Slow, heavy breathing from the dark.");
}

void reset() {
    ::reset();
    if(!present("preserve beast", this_object()) && random(10) < 8)
        clone_object(MON + "preserve_beast")->move(this_object());
}
