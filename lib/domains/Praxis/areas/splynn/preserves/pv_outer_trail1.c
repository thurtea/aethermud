/* /domains/Praxis/areas/splynn/preserves/pv_outer_trail1.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Outer Trail");
    set_long(
        "The trail narrows between waxy purple leaves as tall as a man. Claw "
        "marks score the bark of a bone-white tree at shoulder height.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_trailhead",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_outer_trail2",
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_fern_hollow",
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_mud_wallow"
    ]));
    set_items(([
        "claw marks" : "Deep parallel gouges. Whatever made them was taller than you."
    ]));
}

void reset() {
    ::reset();
    if(!present("preserve beast", this_object()) && random(10) < 4)
        clone_object(MON + "preserve_beast")->move(this_object());
}
