/* /domains/Praxis/areas/splynn/splynn_church.c
   catacombs-20261210 (owner default 2026-12-10, from the owner's recollection: "Splynn: catacombs below the
   church, full of traps and other dangers, with a secret base in them"). The church's real place in Splynn is not
   recalled (NEEDS OWNER VERIFICATION, docs/finish-list.md); default: west of the West Road, above the existing
   catacombs. */

#include <std.h>
#include <rooms.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 1);
    set_property("indoors", 1);
    set_short("Old Church, Splynn");
    set_long(
        "A small stone church, older than the city that grew up around it.\n"
        "The pews are gone and the windows are empty frames. Nobody has held a\n"
        "service here in a very long time, and nothing in Splynn seems to want\n"
        "to come inside.\n\n"
        "Behind the bare altar a narrow stair cut into the floor leads down\n"
        "into the dark. The West Road is back to the east.");
    set_exits( ([
        "east" : "/domains/Praxis/areas/splynn/splynn_west_road",
        "down" : "/domains/Praxis/areas/splynn/catacomb_entrance"
    ]) );
    set_items( ([
        "altar"   : "A bare stone altar. The stair down begins right behind it.",
        "stair"   : "Narrow steps cut into the stone floor, worn hollow in the middle.\n"
                    "They lead down to the catacombs.",
        "windows" : "Empty stone frames. No glass has been in them for years.",
        "floor"   : "Old flagstones, cracked. The stair behind the altar goes down."
    ]) );
    set_listen("default", "Nothing from the street. From the stair, cold air and silence.");
}
