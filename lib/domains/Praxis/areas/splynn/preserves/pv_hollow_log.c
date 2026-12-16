/* /domains/Praxis/areas/splynn/preserves/pv_hollow_log.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Hollow Log");
    set_long(
        "A fallen trunk lies across the ground, hollow and wide enough to crawl "
        "through. Something has lined the inside with shredded leaves.\n");
    set_exits(([
        "north" : "/domains/Praxis/areas/splynn/preserves/pv_deep_trail1",
        "west" : "/domains/Praxis/areas/splynn/preserves/pv_sinkhole"
    ]));
    set_items(([
        "log" : "The hollow is dry inside and smells of animal.",
        "leaves" : "Shredded leaves arranged like a nest."
    ]));
    set_smell("default", "Animal musk.");
}

void reset() {
    ::reset();
}
