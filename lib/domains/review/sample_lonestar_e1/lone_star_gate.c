/* AetherMUD Studio generated room. Edit it in AetherMUD Studio; a hand edit makes Studio
   open it read-only. studio-room: /domains/review/sample_lonestar_e1/lone_star_gate studio-hash: 6f4082ca5e6e035d370b4116262d645f0b98d5c5009ab5c6a8610e0d2932fa7c
   studio-kind: preserved studio-origin: /domains/LoneStar/areas/lone_star_gate origin-sha256: b3063c885e0a9e5fc7e89bfbc567bb9fb56e2c15a1c825ed193425a50cfa2714
   Copied from a hand-written room: Studio rewrites only set_short, set_long and set_exits;
   all other code is kept exactly as written. */
// /domains/LoneStar/areas/lone_star_gate.c
// Lone Star complex outer gate -- checkpoint on the eastern road.

#define NPC_PATH "/domains/LoneStar/npcs/"

#include <std.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 3);
    set_property("indoors", 0);
    set_property("no attack", 0);
    set_property("vehicle_accessible", 1);
    set_short("Lone Star: Outer Gate");
    set_long(
        "A reinforced Coalition checkpoint spans the road.  Two guard towers\n"
        "rise on either side, each manned by Dog Boys with clear sightlines\n"
        "down the approach.  The gate itself is a thick alloy barrier bearing\n"
        "the Coalition skull insignia painted in faded white.\n\n"
        "A sign overhead reads: LONE STAR GENETICS RESEARCH COMPLEX / CLASS IV\n"
        "RESTRICTED / AUTHORIZED PERSONNEL ONLY / VIOLATORS WILL BE DETAINED.");
    set_exits( ([
        "west" : "/domains/Praxis/areas/nexus_approach",
        "east" : "/domains/review/sample_lonestar_e1/lone_star_plaza",
        "north" : "/domains/review/sample_lonestar_e1/lone_star_perimeter"
    ]) );
    set_listen("default",
        "Wind across flat ground.  The low hum of the gate's power supply.");
    set_smell("default",
        "Dust and the faint chemical smell of industrial coating on the alloy gate.");
    set_items( ([
        "gate"     : "A thick alloy barrier, Coalition-issue.  The skull logo is painted across it in faded white.",
        "towers"   : "Two guard towers with clear sightlines down the road.  Dog Boys at the top.",
        "sign"     : "LONE STAR GENETICS RESEARCH COMPLEX / CLASS IV RESTRICTED / AUTHORIZED PERSONNEL ONLY / VIOLATORS WILL BE DETAINED.",
        "skull"    : "The Coalition skull insignia, painted large on the gate barrier.",
        "checkpoint" : "A standard Coalition military checkpoint.  Well-maintained."
    ]) );
}

void reset() {
    ::reset();
    if(!present("Dog Boy guard", this_object()))
        clone_object(NPC_PATH + "cs_dog_boy_guard.c")->move(this_object());
}
