/* /domains/wizards/mb_test.c
   maptest-20261127 version 2: a staff-only test room so the owner can confirm that a
   file written by MUD Bot arrives intact (install, update, goto), and that the
   spacing batch display fix works. The long description below contains, ON
   PURPOSE, two spaces after each period and a trailing space at the end of the
   second line. Do not "fix" them here; the spacing batch must fix them on display.
   Nothing links to this room; the only exit leads back to the lounge. */

#include <std.h>
#include <rooms.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 3);
    set_property("indoors", 1);
    set_property("no attack", 1);
    set_short("MUD Bot Test Room");
    set_long(
        "A small, bare test chamber off the staff lounge.  Two brass plates hang\n"
        "on the wall.  One is marked version, the other spacing. \n"
        "If you can read the plates, the file was installed and loaded exactly as written.\n"
    );
    set_items( ([
        ({ "plate", "brass plate", "version", "version plate" }) :
            "The plate reads: maptest-20261127, version 2.\n",
        ({ "spacing", "spacing plate" }) :
            "The plate reads: This room's description is written with two spaces after\n"
            "each period and one trailing space after the word spacing. Before the spacing\n"
            "batch is installed you will see those double spaces. After it is installed,\n"
            "every sentence in the room description is followed by exactly one space and\n"
            "no line ends in a space.\n"
    ]) );
    set_exits( ([ "out" : "/domains/wizards/lounge" ]) );
}
