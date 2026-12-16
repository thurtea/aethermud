/* /domains/Praxis/areas/splynn/preserves/pv_mud_wallow.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Mud Wallow");
    set_long(
        "A wide pool of grey mud where something heavy rolls to cool itself. The "
        "bank is churned into ridges and the smell is thick.\n");
    set_exits(([
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_outer_trail1",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_broken_snare"
    ]));
    set_items(([
        "mud" : "Grey, warm and deep. Bubbles rise slowly from somewhere below."
    ]));
    set_smell("default", "Rank mud and musk.");
    set_listen("default", "Slow bubbles breaking.");
}

void reset() {
    ::reset();
    if(!present("preserve beast", this_object()) && random(10) < 5)
        clone_object(MON + "preserve_beast")->move(this_object());
}
