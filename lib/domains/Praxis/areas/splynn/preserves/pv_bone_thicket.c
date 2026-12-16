/* /domains/Praxis/areas/splynn/preserves/pv_bone_thicket.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Bone Thicket");
    set_long(
        "Thorny brush grows over a scatter of old bones, some of them clearly "
        "from creatures never seen on Earth. The thorns have grown through the "
        "ribcages.\n");
    set_exits(([
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_deep_trail1",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_stalker_ridge"
    ]));
    set_items(([
        "bones" : "Long bones, skulls with too many eye sockets, a jaw as wide as a doorway.",
        "thorns" : "Black thorns, sharp enough to cut leather."
    ]));
    set_smell("default", "Old bone and dust.");
}

void reset() {
    ::reset();
    if(!present("jungle stalker", this_object()) && random(10) < 5)
        clone_object(MON + "jungle_stalker")->move(this_object());
}
