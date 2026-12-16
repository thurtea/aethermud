// /domains/newcamelot/areas/europe_road.c
// Rolling hills south of New Camelot gate.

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
    set_property("light", 3);
    set_property("indoors", 0);
    set_short("Europe Road, Southern Approach");
    set_long(
        "Rolling hills and dense forest stretch south as far as you can see.\n"
        "The road here is ancient cobblestone, worn smooth by centuries of\n"
        "travel. Wildflowers grow in the cracks between stones. The air\n"
        "smells of rain and green growing things.\n\n"
        "The spires of New Camelot are visible to the north behind you.");
    set_exits( ([
        "north" : "/domains/newcamelot/areas/camelot_gate",
        "south" : "/domains/newcamelot/areas/black_forest",
        "west"  : "/domains/Praxis/areas/long_road",
        "east"  : "/domains/NGR/areas/NGR_gate"
    ]) );
    set_listen("default",
        "Wind through the forest. Birdsong. The distant bells of New Camelot.");
    set_smell("default",
        "Rain, green grass, wildflowers, and old stone.");
    set_items( ([
        "road" : "Ancient cobblestone. Older than memory.",
        "hills" : "Rolling green hills stretching south. Peaceful.",
        "forest" : "Dense old-growth forest lining the road.",
        "flowers" : "Wildflowers growing in the cracks of the old road.",
        "spires" : "The towers of New Camelot, visible to the north."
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

