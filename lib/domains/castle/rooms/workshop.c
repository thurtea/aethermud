/* /domains/castle/rooms/workshop.c
   testchar-20261126: the castle workshop (staff only, via castle_room). Wraps 'testchar' for the wizard
   standing here: 'presets' lists them, 'prepare <preset>' applies one to your designated test character. */
#include <std.h>
inherit "/domains/castle/std/castle_room";

int do_presets(string str);
int do_prepare(string str);

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 1);
    set_short("The Castle Workshop");
    set_long("A cluttered workshop where wizards prepare their test characters. A slate on the wall lists "
        "presets, and a brass speaking tube leads out into the world.\nType 'presets' to see them and "
        "'prepare <preset>' to apply one to your designated test character (see: help testchar).\n");
    set_items(([ "slate" : "Chalked on the slate: presets, prepare <preset>, and help testchar.",
                 "tube" : "A brass speaking tube. Whatever is prepared here reaches your test character wherever it is." ]));
}

void init() {
    ::init();
    add_action("do_presets", "presets");
    add_action("do_prepare", "prepare");
}

int do_presets(string str) { return (int)"/cmds/mortal/_testchar"->cmd_testchar("presets"); }

int do_prepare(string str) {
    if(!str) { write("Prepare which preset? Type 'presets' to see them.\n"); return 1; }
    return (int)"/cmds/mortal/_testchar"->cmd_testchar("apply " + str);
}
