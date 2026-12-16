/* /domains/Praxis/areas/splynn/preserves/pv_barrier_n.c
   preserves-20261126: the Splynn Preserves (zone-expansion-plan.md Sprint 4). Original text.
   Spawns in reset() with present() guards; existing monsters only. */
#include <std.h>

#define MON "/domains/Praxis/monsters/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("The Preserves: Northern Barrier Line");
    set_long(
        "The invisible barrier hums here, close enough that the hair on your arms "
        "rises. Small creatures lie dead along an exact straight line where they "
        "tried to cross it.\n");
    set_exits(([
        "south" : "/domains/Praxis/areas/splynn/preserves/pv_trailhead"
    ]));
    set_items(([
        "line" : "A straight line of small dead creatures marks the barrier."
    ]));
    set_smell("default", "Ozone.");
    set_listen("default", "A low, steady electric hum.");
}

void reset() {
    ::reset();
}
