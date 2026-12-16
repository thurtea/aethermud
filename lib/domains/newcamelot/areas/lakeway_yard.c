/* /domains/newcamelot/areas/lakeway_yard.c
   Work yard behind the armoury.
   lakeway-20261127 (owner request 2026-11-27): path northeast of the armoury to a swimmable lake. */

#include <std.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("Armoury Work Yard");
    set_long(
        "A cramped yard behind the armoury, walled with rough stone.\n"
        "Broken shield rims and cracked hafts are stacked for scrap.\n"
        "A narrow lane leads north between the city walls."
    );
    set_exits( ([
        "southwest" : "/domains/newcamelot/areas/camelot_armoury",
        "north" : "/domains/newcamelot/areas/lakeway_lane"
    ]) );
    set_listen("default",
        "The muffled ring of the forge through the wall.");
    set_smell("default",
        "Rust, coal smoke, and damp stone.");
    set_items( ([
        "yard" : "A small walled yard used for scrap and storage.",
        "scrap" : "Bent rims, cracked hafts, and rusted rivets waiting for the forge.",
        "lane" : "A narrow lane running north, away from the busy streets."
    ]) );
}
