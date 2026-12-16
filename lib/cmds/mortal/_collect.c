// /cmds/mortal/_collect.c
// Take equipment that is held for you because you could not carry it
// (release-20261121):
//  - starting or OCC equipment too heavy when it was granted, and
//  - your own items that no longer fit when you logged in (kept with their
//    damage, charge and contents; they are never dropped on the floor).
// Each held item is given back at most once: it leaves the held list only
// after it is in your inventory.

#include <std.h>
#include <daemons.h>

inherit DAEMON;

int cmd_collect(string str) {
    object pl;
    mixed *res;
    string *got, *held;

    pl = this_player();
    if(!pl) return 0;
    if(!sizeof((string *)RIFTS_START_D->query_pending_kit(pl)) &&
       (int)pl->query_held_count() < 1) {
        write("Nothing is being held for you.\n");
        return 1;
    }
    got = ({}); held = ({});
    if((int)pl->query_held_count() > 0) {
        res = (mixed *)pl->collect_held_items();
        got += (string *)res[0]; held += (string *)res[1];
    }
    if(sizeof((string *)RIFTS_START_D->query_pending_kit(pl))) {
        res = (mixed *)RIFTS_START_D->collect_pending_kit(pl);
        got += (string *)res[0]; held += (string *)res[1];
    }
    if(sizeof(got))
        write("You collect: " + implode(got, ", ") + ".\n");
    if(sizeof(held))
        write("Still held for you (too heavy to carry now): " +
            implode(held, ", ") + ".\nMake room or grow stronger, then type "
            "'collect' again.\n");
    return 1;
}

void help() {
    write("Syntax: collect\n\n"
        "Takes equipment that is held for you because you could not carry it:\n"
        "starting or OCC equipment that was too heavy when you received it, and\n"
        "your own items that no longer fit when you logged in. Anything you still\n"
        "cannot carry stays held, and you can try again later.\n");
}
