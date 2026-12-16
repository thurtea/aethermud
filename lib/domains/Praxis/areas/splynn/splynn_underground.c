/* /d/Praxis/areas/splynn/splynn_underground.c
   The buried chamber: reached by digging through the Splynn Market plaza.
   The EX-5 Behemoth starts here. ex5-20261208: boarding moved to the exterior object
   (/domains/Praxis/vehicles/ex5/ex5_exterior.c), which is only here while the EX-5 is
   parked here and honors the hull lock; 'refuel ex-5' at the pump. */

#include <std.h>
#include <rooms.h>

#define EX5_D "/daemon/ex5_d"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 1);
    set_property("indoors", 1);
    set_property("vehicle_accessible", 1);
    set_property("ex5_accessible", 1);
    set_short("Buried Chamber: The EX-5");
    set_long(
        "You are in a vast underground chamber carved by the collapse of a\n"
        "pre-Rifts substructure. Emergency lighting from cracked glow-strips\n"
        "casts pale blue light across the walls. The air is thick with dust\n"
        "and machine oil. The chamber is big enough to hold a giant robot.\n\n"
        "A fuel pump conduit is bolted to the north wall. It connects to\n"
        "underground fuel reserves. Type 'refuel ex-5' to refuel the EX-5\n"
        "when it is parked here.\n\n"
        "Exit: up (the tunnel you fell through, which has collapsed and must be\n"
        "re-dug from above to use again).");
    set_exits( ([
        "up" : "/domains/Praxis/areas/splynn/splynn_market"
    ]) );
    set_listen("default",
        "The drip of water somewhere deeper, the settling of old stone,\n"
        "and the faint tick of cooling metal from the EX-5.");
    set_smell("default",
        "Machine oil, stone dust, and the faint metallic smell of old MDC armor.");
    set_items( ([
        "fuel pump" : "A conduit pump bolted to the north wall. A thick hose snakes\n"
                       "from it toward the EX-5's fuel port. Type 'refuel ex-5' to use it.",
        "glow strips": "Emergency lighting strips, cracked and flickering but functional.\n"
                       "They have been here a very long time.",
        "chamber" : "The walls show the marks of a violent collapse: sheared stone,\n"
                       "bent rebar, crushed conduit. Whatever happened here was catastrophic.",
        "tunnel" : "The hole you fell through. It is above you. The edges have\n"
                       "collapsed inward. Someone would need to dig again from above."
    ]) );
}

void init() {
    ::init();
    add_action("cmd_refuel_ex5", "refuel");
}

int cmd_refuel_ex5(string str) {
    if(!str) return 0;
    str = lower_case(str);
    if(strsrch(str, "ex-5") == -1 && strsrch(str, "ex5") == -1 &&
       strsrch(str, "behemoth") == -1) return 0;
    if(find_object((string)EX5_D->query_current_room()) != this_object()) {
        write("The EX-5 is not parked here. The pump hose hangs uselessly.\n");
        return 1;
    }
    EX5_D->refuel(this_player());
    tell_room(this_object(),
        (string)this_player()->query_cap_name() + " refuels the EX-5 Behemoth from the pump.\n",
        ({ this_player() }));
    return 1;
}

void reset() {
    ::reset();
    catch(EX5_D->ensure_exterior());
}
