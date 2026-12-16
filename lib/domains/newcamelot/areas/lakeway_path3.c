/* /domains/newcamelot/areas/lakeway_path3.c
   Footpath near the reeds.
   lakeway-20261127 (owner request 2026-11-27): path northeast of the armoury to a swimmable lake. */

#include <std.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("Footpath by the Reeds");
    set_long(
        "Reeds crowd both sides of the footpath. Through them to the\n"
        "east you can see the flat shine of open water."
    );
    set_exits( ([
        "west" : "/domains/newcamelot/areas/lakeway_path2",
        "east" : "/domains/newcamelot/areas/lakeway_shore"
    ]) );
    set_listen("default",
        "Reeds whispering. Water lapping somewhere ahead.");
    set_smell("default",
        "Wet reeds and mud.");
    set_items( ([
        "path" : "The path narrows between the reeds.",
        "reeds" : "Tall reeds, taller than a man.",
        "water" : "Open water lies just ahead to the east."
    ]) );
}
