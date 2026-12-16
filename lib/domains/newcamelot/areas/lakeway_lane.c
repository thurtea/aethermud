/* /domains/newcamelot/areas/lakeway_lane.c
   Quiet lane north of the armoury yard.
   lakeway-20261127 (owner request 2026-11-27): path northeast of the armoury to a swimmable lake. */

#include <std.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("A Quiet Lane");
    set_long(
        "A quiet lane runs along the inside of the city wall. Few people\n"
        "come this way. To the east a worn footpath leaves the city\n"
        "through a gap in the old stonework."
    );
    set_exits( ([
        "south" : "/domains/newcamelot/areas/lakeway_yard",
        "east" : "/domains/newcamelot/areas/lakeway_path1"
    ]) );
    set_listen("default",
        "Wind along the wall. The city sounds far off.");
    set_smell("default",
        "Dust and old mortar.");
    set_items( ([
        "lane" : "Packed earth between old stone walls.",
        "wall" : "The city wall, patched many times over.",
        "gap" : "A gap in the old wall where a footpath runs east."
    ]) );
}
