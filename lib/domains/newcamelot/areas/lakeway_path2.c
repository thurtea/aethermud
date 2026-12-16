/* /domains/newcamelot/areas/lakeway_path2.c
   Footpath through scattered trees.
   lakeway-20261127 (owner request 2026-11-27): path northeast of the armoury to a swimmable lake. */

#include <std.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("Footpath Among the Trees");
    set_long(
        "The footpath winds east between scattered birch trees. The\n"
        "ground grows soft and damp underfoot."
    );
    set_exits( ([
        "west" : "/domains/newcamelot/areas/lakeway_path1",
        "east" : "/domains/newcamelot/areas/lakeway_path3"
    ]) );
    set_listen("default",
        "Birds in the branches.");
    set_smell("default",
        "Damp earth and birch bark.");
    set_items( ([
        "path" : "The path is softer here, marked with old boot prints.",
        "trees" : "Pale birch trees with peeling bark."
    ]) );
}
