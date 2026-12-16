/* /domains/newcamelot/areas/garden_fountain_shaft.c
   gardenbase-20261210: below the court garden fountain (owner recollection: a hidden base with a bunch of rooms
   lay under it). Who built or holds the base is not recalled: NEEDS OWNER VERIFICATION (docs/finish-list.md).
   Reached only by 'enter fountain' while wearing the silver leaf necklace. */

#include <std.h>
#include <rooms.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 1);
    set_property("indoors", 1);
    set_short("Beneath the Fountain");
    set_long(
        "A round stone shaft directly below the garden fountain. Water falls\n"
        "through the basin floor above in a thin, glowing sheet and vanishes\n"
        "into a channel in the floor without a sound. Roots from the garden\n"
        "push through the walls here, silver-leafed even in the dark.\n\n"
        "A passage leads south. Above, the falling water is the only way back.");
    set_exits( ([
        "up"    : "/domains/newcamelot/areas/camelot_garden",
        "south" : "/domains/newcamelot/areas/garden_base_hall"
    ]) );
    set_items( ([
        "water"   : "It falls from the basin above and is swallowed by the floor channel.",
        "roots"   : "Garden roots, silver-leafed and slowly moving. Some say the gardens are alive.",
        "channel" : "A narrow channel cut into the floor. The water goes somewhere below."
    ]) );
    set_listen("default", "Falling water, and very faintly, roots creaking in the walls.");
}
