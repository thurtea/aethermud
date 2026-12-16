// /d/Praxis/areas/splynn/splynn_west_road.c
// West road off the south road, leading toward the back alley district.

#include <std.h>
#include <rooms.h>

inherit ROOM;

/* starter-20261209 (owner go 2026-12-09, docs/path-to-playable.md): a starter hunting room. Missing NPCs come back
   every STARTER_REFILL seconds (a room call_out), not only at the 30-minute room reset. Values are owner decisions
   (docs/owner-decisions.md, Needs owner 2026-12-09): refill time and, for New Camelot and Splynn, which NPC. */
#define STARTER_REFILL 600

/* The starter NPC (owner decision; recommended default: the Chi-Town road bandit, 1 vibro-knife hit, 200 XP through
   its own death hook). STARTER_COUNT of them are kept here. */
#define STARTER_NPC   "/domains/chitown/monsters/bandit"
#define STARTER_COUNT 2

void spawn_starters();

void create() {
    ::create();
    call_out("refill", STARTER_REFILL);
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("West Road, Splynn");
    set_long(
        "A narrower road running west from the south road, less trafficked\n"
        "and notably grimier than the main market area. The buildings here\n"
        "have no signs. The light is worse. The people who do pass through\n"
        "move like they know exactly where they are going and do not want to\n"
        "be asked about it.\n\n"
        "The road ends to the south in a cramped alley district, the kind\n"
        "of place that only exists because the city's designers left it\n"
        "out of their plans intentionally. To the west stands a small stone\n"
        "church, far older than anything else on the street.");
    set_exits( ([
        "east" : "/domains/Praxis/areas/splynn/splynn_south_road",
        "south" : "/domains/Praxis/areas/splynn/splynn_back_alley",
        "west"  : "/domains/Praxis/areas/splynn/splynn_church"
    ]) );
    set_listen("default",
        "Distant market noise, and closer: something metallic being dragged\n"
        "across stone somewhere to the south.");
    set_smell("default",
        "Wet stone, machine oil, and something chemical being vented\n"
        "from one of the unmarked buildings.");
    set_items( ([
        "buildings" : "Unmarked, windowless. Whatever happens here,\n"
                      "nobody wants it advertised.",
        "road" : "Narrower than the main streets, with rougher stone.\n"
                      "The city planners left this district off the official maps.",
        "church" : "A small stone church to the west. Its door stands open.\n"
                      "People say the catacombs lie below it.",
        "light" : "Dimmer than the market. The overhead bioluminescent panels\n"
                      "that illuminate the main plaza do not extend here."
    ]) );
}

void reset() {
    ::reset();
    spawn_starters();
}

/* starter-20261209: keeps STARTER_COUNT starter NPCs in the room. */
void spawn_starters() {
    object *inv;
    int i, n;

    inv = all_inventory(this_object());
    n = 0;
    for(i = 0; i < sizeof(inv); i++)
        if(inv[i] && living(inv[i]) && base_name(inv[i]) == STARTER_NPC) n++;
    while(n < STARTER_COUNT) {
        clone_object(STARTER_NPC)->move(this_object());
        n++;
    }
}

void refill() {
    spawn_starters();
    call_out("refill", STARTER_REFILL);
}

