/* /domains/Praxis/areas/splynn/preserves/pv_insect_mound.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Insect Mound");
    set_long(
        "A mound of chewed resin rises taller than a man, riddled with tunnels. A "
        "dry clicking comes from deep inside it.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_rift_scar",
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_heart_path",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_hive_edge"
    ]));
    set_items(([
        "mound" : "Hardened resin, chewed and shaped. The tunnels are wide enough for something large."
    ]));
    set_smell("default", "Sharp chemical tang.");
    set_listen("default", "Clicking, deep inside the mound.");
}

void reset() {
    ::reset();
    if(!present("xiticix warrior", this_object()) && random(10) < 6)
        clone_object(MON + "xiticix_warrior")->move(this_object());
}
