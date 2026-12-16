/* /domains/Praxis/areas/splynn/preserves/pv_game_track.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Game Track");
    set_long(
        "A narrow game track runs under low branches, worn smooth by many feet "
        "and paws. Tufts of strange fur cling to the thorns.\n");
    set_exits(([
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_outer_trail2",
        "east" : "/domains/Praxis/areas/splynn/preserves/pv_fern_hollow"
    ]));
    set_items(([
        "fur" : "Blue-black fur, coarse as wire."
    ]));
    set_listen("default", "Something padding softly ahead.");
}

void reset() {
    ::reset();
    if(!present("jungle stalker", this_object()) && random(10) < 4)
        clone_object(MON + "jungle_stalker")->move(this_object());
}
