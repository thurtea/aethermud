/* /domains/newcamelot/areas/garden_base_hall.c
   gardenbase-20261210: the hidden base under the court garden. Purpose and holders: NEEDS OWNER VERIFICATION
   (docs/finish-list.md). Default menace: the garden's own magic thornbushes (existing NPC, level 2). */

#include <std.h>
#include <rooms.h>

#define BUSH_PATH "/domains/Praxis/monsters/magic_bush"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 1);
    set_property("indoors", 1);
    set_short("Hidden Hall");
    set_long(
        "A long vaulted hall under the garden, built of the same pale stone as\n"
        "the garden walls above. Empty brackets line the walls where lamps once\n"
        "hung. The roots of the garden have broken through the ceiling and grown\n"
        "down the walls, thick as arms in places.\n\n"
        "The hall continues east. North is the shaft below the fountain.");
    set_exits( ([
        "north" : "/domains/newcamelot/areas/garden_fountain_shaft",
        "east"  : "/domains/newcamelot/areas/garden_base_cellar"
    ]) );
    set_items( ([
        "brackets" : "Iron lamp brackets, empty and rusted.",
        "roots"    : "Thick silver-leafed roots grown down the walls from the garden above."
    ]) );
}

void reset() {
    ::reset();
    if(!present("magic bush", this_object()))
        clone_object(BUSH_PATH)->move(this_object());
}
