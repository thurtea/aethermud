/* AetherMUD Studio generated room. Edit it in AetherMUD Studio; a hand edit makes Studio
   open it read-only. studio-room: /domains/review/sample_lonestar_e1/lone_star_plaza studio-hash: 3e5a691a06fb3fc6327d9e2c9474d94ae96702a31ef1b863a221af43d45cb5f0
   studio-kind: preserved studio-origin: /domains/LoneStar/areas/lone_star_plaza origin-sha256: bfbf1fbd937bb1ad57e5caba5c2245008604062dd5c0f2904c973fcaf32eb6a1
   Copied from a hand-written room: Studio rewrites only set_short, set_long and set_exits;
   all other code is kept exactly as written. */
// /domains/LoneStar/areas/lone_star_plaza.c
// Lone Star complex interior plaza -- open area between the main buildings.

#define NPC_PATH "/domains/LoneStar/npcs/"

#include <std.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 3);
    set_property("indoors", 0);
    set_property("vehicle_accessible", 0);
    set_short("Lone Star: Complex Plaza THIS IS A TEST");
    set_long(
        "The interior plaza of Lone Star is a wide paved square between the\n"
        "research buildings and the barracks block.  Prefab Coalition buildings\n"
        "in uniform gray rise on three sides.  A central flagpole flies the\n"
        "Coalition banner above a concrete plinth with an inscription.\n\n"
        "Research staff in white lab coats move briskly between buildings.  Dog\n"
        "Boy soldiers patrol in pairs along the perimeter.  The air smells of\n"
        "antiseptic and ozone.");
    set_exits( ([
        "west" : "/domains/review/sample_lonestar_e1/lone_star_gate",
        "north" : "/domains/review/sample_lonestar_e1/lone_star_lab",
        "east" : "/domains/review/sample_lonestar_e1/lone_star_barracks",
        "south" : "/domains/review/sample_lonestar_e1/lone_star_supply"
    ]) );
    set_listen("default",
        "Boots on pavement.  A distant bark from deeper in the facility.  The flutter of the Coalition banner.");
    set_smell("default",
        "Antiseptic cleaning solution overlaid with the faint chemical tang of genetic lab work.");
    set_items( ([
        "flagpole" : "A standard Coalition flagpole, the skull-on-black banner flying overhead.",
        "banner"   : "The Coalition skull banner, black on white.  Emperor Prosek's symbol.",
        "plinth"   : "A concrete base with a bronze plaque.  It reads: LONE STAR COMPLEX, ESTABLISHED YEAR 64 P.A.",
        "plaque"   : "Bronze.  LONE STAR COMPLEX, ESTABLISHED YEAR 64 P.A.",
        "buildings": "Identical prefab Coalition gray, labeled by number rather than name.",
        "staff"    : "Scientists and technicians moving between buildings with purpose."
    ]) );
}

void reset() {
    ::reset();
    if(!present("Dog Boy guard", this_object()))
        clone_object(NPC_PATH + "cs_dog_boy_guard.c")->move(this_object());
    if(!present("Coalition scientist", this_object()))
        clone_object(NPC_PATH + "coalition_scientist.c")->move(this_object());
}
