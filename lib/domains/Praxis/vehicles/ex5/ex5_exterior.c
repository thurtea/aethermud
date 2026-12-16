/* /domains/Praxis/vehicles/ex5/ex5_exterior.c
   ex5-20261208: the EX-5 Behemoth as seen from outside. /daemon/ex5_d keeps one clone in the room where the
   EX-5 is parked (ensure_exterior), so it can be boarded wherever it stands. Boarding honors the hull lock
   that already exists in the daemon (lock in the hull, unlock <pin> here). */

#include <std.h>

inherit OBJECT;

#define EX5_D    "/daemon/ex5_d"
#define EX5_HULL "/domains/Praxis/vehicles/ex5/ex5_hull"

void create() {
    ::create();
    set_name("ex-5");
    set_id( ({ "ex-5", "ex5", "behemoth", "ex-5 behemoth", "robot", "giant robot" }) );
    set_short("an EX-5 Behemoth");
    set_long(
        "The EX-5 Behemoth: two hundred and forty metric tons of MDC-plated\n"
        "giant robot. The hull access hatch is on its lower torso.\n"
        "Type 'enter ex-5' to board. If the hatch is locked, type 'unlock <pin>'.");
    set_prevent_get("The EX-5 weighs two hundred and forty metric tons.");
}

void init() {
    ::init();
    add_action("cmd_enter", "enter");
    add_action("cmd_unlock", "unlock");
}

int cmd_unlock(string str) {
    int pin;

    if(!str || sscanf(str, "%d", pin) != 1) return 0;
    if(pin < 0 || pin > 9999) {
        write("Syntax: unlock <4-digit pin>\n");
        return 1;
    }
    if(!(int)EX5_D->query_hull_locked()) {
        write("The EX-5 access hatch is not locked.\n");
        return 1;
    }
    if((int)EX5_D->try_unlock_hull(pin)) {
        write("The EX-5 access hatch unlocks with a heavy clunk.\n");
        return 1;
    }
    write("Incorrect PIN.\n");
    return 1;
}

int cmd_enter(string str) {
    object hull, env;

    if(!str) return 0;
    str = lower_case(str);
    if(strsrch(str, "ex-5") == -1 && strsrch(str, "ex5") == -1 &&
       strsrch(str, "behemoth") == -1) return 0;
    env = environment(this_player());
    if(!env || env != environment(this_object())) return 0;
    if((int)EX5_D->query_hull_locked()) {
        write("The EX-5 access hatch is locked. Type 'unlock <pin>' to open it.\n");
        return 1;
    }
    EX5_D->sync_exits();
    hull = find_object(EX5_HULL);
    if(!hull) catch(hull = load_object(EX5_HULL));
    if(!hull) {
        write("The EX-5 cannot be entered right now.\n");
        return 1;
    }
    if(this_player()->move(hull)) {
        write("You cannot enter the EX-5.\n");
        return 1;
    }
    write("You climb through the hull access hatch into the EX-5 Behemoth.\n");
    tell_room(env,
        (string)this_player()->query_cap_name() + " climbs into the EX-5 Behemoth.\n",
        ({ this_player() }));
    this_player()->describe_current_room(1);
    return 1;
}

int remove() {
    catch(EX5_D->exterior_removed());
    return ::remove();
}
