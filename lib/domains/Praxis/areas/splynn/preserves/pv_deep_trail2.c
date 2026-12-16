/* /domains/Praxis/areas/splynn/preserves/pv_deep_trail2.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Deep Trail West");
    set_long(
        "The trail follows a dry streambed west. Stones in the bed are scorched "
        "black in patches where energy weapons missed their targets.\n");
    set_exits(([
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_deep_trail1",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_nomad_trail",
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_stalker_ridge",
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_sinkhole"
    ]));
    set_items(([
        "stones" : "River stones with black scorch marks from laser fire."
    ]));
}

void reset() {
    ::reset();
    if(!present("xiticix warrior", this_object()) && random(10) < 3)
        clone_object(MON + "xiticix_warrior")->move(this_object());
}
