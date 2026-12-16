/* /domains/newcamelot/areas/garden_base_cellar.c
   gardenbase-20261210: the far room of the hidden base under the court garden. Contents and purpose: NEEDS OWNER
   VERIFICATION (docs/finish-list.md); nothing is placed here until the owner recalls it. */

#include <std.h>
#include <rooms.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 1);
    set_property("indoors", 1);
    set_short("Root Cellar");
    set_long(
        "A low cellar at the end of the hidden hall. Stone shelves are cut into\n"
        "every wall, all of them bare. Roots have wrapped the shelves so tightly\n"
        "that some have cracked. Whoever used this place took everything with\n"
        "them, or never finished bringing it.\n\n"
        "The hall lies back to the west.");
    set_exits( ([
        "west" : "/domains/newcamelot/areas/garden_base_hall"
    ]) );
    set_items( ([
        "shelves" : "Stone shelves, bare and root-wrapped.",
        "roots"   : "Silver-leafed roots wrapped around the shelves."
    ]) );
}
