/* /domains/newcamelot/areas/lakeway_path1.c
   Footpath east of the city wall.
   lakeway-20261127 (owner request 2026-11-27): path northeast of the armoury to a swimmable lake. */

#include <std.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("An Eastern Footpath");
    set_long(
        "A worn footpath heads east through tall grass outside the wall.\n"
        "The city rises behind you to the west."
    );
    set_exits( ([
        "west" : "/domains/newcamelot/areas/lakeway_lane",
        "east" : "/domains/newcamelot/areas/lakeway_path2"
    ]) );
    set_listen("default",
        "Grass rustling in the wind.");
    set_smell("default",
        "Grass and turned earth.");
    set_items( ([
        "path" : "A narrow dirt path worn by foot traffic.",
        "grass" : "Tall grass bending in the wind."
    ]) );
}
