/* /domains/Praxis/areas/stall_test.c
 * Isolated test room for the vendor stall system. Temporary: reached from
 * the Highway 666 checkpoint test zone only.
 */

#include <std.h>
#include <rooms.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 3);
    set_property("indoors", 1);
    set_short("Test Stall Alcove");
    set_long(
      "A cramped alcove behind the ruined checkpoint wall, swept clean and "
      "propped up with salvaged ferrocrete panels. A single vendor stall "
      "stands against the back wall. This room exists to test player-run "
      "vendor stalls.");
    set_exits( ([
        "out" : "/domains/Praxis/areas/test_zone"
    ]) );
}

void reset() {
    object s;

    ::reset();
    if(!present("shop stall", this_object())) {
        s = new("/domains/Praxis/obj/shop_stall");
        s->set_shop_id("test_stall");
        s->move(this_object());
    }
}
