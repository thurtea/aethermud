/* /domains/Praxis/areas/splynn/splynn_lockers.c
   lockers-20261126: Splynn storage lockers (proposed-features.md). Commands here: locker, store <item>,
   retrieve <item> [amount]. Contents are kept by /daemon/locker_d.c, one locker per character. */
#include <std.h>
inherit ROOM;

int cmd_locker(string str);
int cmd_store(string str);
int cmd_retrieve(string str);

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 1);
    set_property("no attack", 1);
    set_short("Splynn: Storage Lockers");
    set_long(
        "Rows of dented steel lockers fill this narrow hall off the Guild Row, each\n"
        "door stencilled with a number and sealed by a palm plate. A bored attendant\n"
        "booth sits empty by the door. A painted sign lists the rules.\n");
    set_items(([
        ({ "lockers", "locker" }) : "Steel lockers. Yours opens to your palm: type 'locker' to look inside.",
        "sign" : "LOCKERS: 'locker' shows yours. 'store <item>' puts one unused item in. 'retrieve <item> [amount]' takes it out. Worn, wielded, damaged or loaded items are refused.",
        "booth" : "An empty attendant booth. A note on the glass says: Back soon.",
    ]));
    set_exits(([ "west" : "/domains/Praxis/areas/splynn/splynn_guild_row" ]));
    set_smell("default", "Machine oil and old sweat.");
    set_listen("default", "Locker doors clang somewhere down the row.");
}

void init() {
    ::init();
    add_action("cmd_locker", "locker");
    add_action("cmd_store", "store");
    add_action("cmd_retrieve", "retrieve");
}

int cmd_locker(string str) {
    string *c;

    c = (string *)"/daemon/locker_d"->contents(this_player());
    if(!sizeof(c)) { write("Your locker is empty.\n"); return 1; }
    write("Your locker holds:\n  " + implode(c, "\n  ") + "\n");
    return 1;
}

int cmd_store(string str) {
    object ob;
    string r;

    if(!str) { write("Store what?\n"); return 1; }
    if(!(ob = present(str, this_player()))) { write("You are not carrying that.\n"); return 1; }
    r = (string)"/daemon/locker_d"->store(ob, this_player());
    write(r == "" ? "You put it in your locker.\n" : r + "\n");
    return 1;
}

int cmd_retrieve(string str) {
    string what, r;
    int n;

    if(!str) { write("Retrieve what?\n"); return 1; }
    if(sscanf(str, "%s %d", what, n) != 2) { what = str; n = 1; }
    r = (string)"/daemon/locker_d"->retrieve(what, n, this_player());
    write(r == "" ? "You take it out of your locker.\n" : r + "\n");
    return 1;
}
