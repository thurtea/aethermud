/* /d/Praxis/areas/splynn/catacomb_hall.c
   Catacomb main hall, deeper into the complex.
   catacombs-20261210: a pressure-plate dart trap (owner recollection: the catacombs were full of traps). It fires
   once at each player who walks in while it is armed; 'search' finds and jams it until the next reset. Damage is a
   delegated default (docs/owner-decisions.md): 5 hit points, never below 1, nothing for a being without hit points.
   std/room.c create() calls reinitiate() by call_out, which moves everyone to the void and back, so init() runs a
   second time for the first visitor after the room loads; a player is hit at most once in TRAP_GRACE seconds. */

#include <std.h>
#include <rooms.h>

inherit ROOM;

#define TRAP_DAMAGE 5
#define TRAP_GRACE  5

static mapping sprung_at;

void spring_trap(object tp);
int cmd_search(string str);

void create() {
    ::create();
    set_property("light", 0);
    set_property("indoors", 1);
    set_short("Catacomb Hall");
    set_long(
        "A long hall cut from the bedrock, the walls lined with sealed niches\n"
        "stacked floor to ceiling. Each niche is sealed with a carved stone\n"
        "panel. Figures are etched into some of the panels: humans, creatures,\n"
        "things that do not have neat categories.\n\n"
        "The hall runs north back toward the entrance and south toward a chamber\n"
        "where something faint and cold emanates, just at the edge of perception.\n"
        "Whatever this place was built to contain, it was built to last.\n\n"
        "A persistent feeling that you are being observed has not left you since\n"
        "you entered. Nothing is visible. That may not mean anything.");
    set_exits( ([
        "north" : "/domains/Praxis/areas/splynn/catacomb_entrance",
        "south" : "/domains/Praxis/areas/splynn/catacomb_chamber"
    ]) );
    set_listen("default",
        "Nothing. The silence in here has weight. It presses on your ears.");
    set_smell("default",
        "Cold stone. Old dust. Nothing organic has been here in a long time.");
    set_items( ([
        "niches" : "Stone niches sealed with carved panels, stacked in rows\n"
                    "from floor to ceiling along both walls. The carving is intricate\n"
                    "and unfamiliar. This is not any tradition you recognize.",
        "panels" : "Carved stone panels sealing each niche. The figures on them\n"
                    "are not all human. Some have too many limbs. Some have none.",
        "figures" : "Etched into the stone: humans, creatures, beings without\n"
                    "clear anatomy. All of them in postures of supplication\n"
                    "toward something depicted above each niche entrance.",
        "hall" : "Long, low-ceilinged, perfectly straight. The construction\n"
                    "is older than anything above ground in Atlantis.",
        "cold" : "A cold that does not come from the rock. Something ahead\n"
                    "radiates it. It makes the air feel thin.",
        "script" : "There is script on the wall here - older and more deliberate\n"
                    "than the carved niches. Someone added this later. Type:\n"
                    " read script\n"
                    "to study it.",
        "writing" : "Script cut into the wall in a narrow column near the south end.\n"
                    "Type: read script",
        "glyphs" : "A column of unfamiliar glyphs along the south wall, different\n"
                    "from the niche carvings. Type: read script"
    ]) );
}

void init() {
    ::init();
    add_action("cmd_search", "search");
    if(this_player() && userp(this_player()) && !(int)query_property("trap_jammed"))
        spring_trap(this_player());
    add_action("cmd_read_script", "read");
    add_action("cmd_read_script", "decipher");
}

int cmd_read_script(string str) {
    if(!str) return 0;
    str = lower_case(str);
    if(member_array(str, ({"script", "writing", "glyphs", "text",
                           "carving", "wall"})) == -1)
        return 0;
    write("The script is old and eroded, but deliberate. Someone wanted\n"
          "something recorded here without the authority of the niche-builders.\n\n"
          "You make out fragments:\n\n"
          " '...those who walk in shadow serve the order...'\n"
          " '...AERI... ...the first among them, the unnamed blade...'\n"
          " '...seek the rest where the dead carry knowledge...'\n\n"
          "A name cut short. AERI-something. You file it away.\n");
    this_player()->setenv("aerihman_clue_1", "1");
    return 1;
}

void spring_trap(object tp) {
    int hp;
    string who;

    if(!sprung_at) sprung_at = ([]);
    who = file_name(tp);
    if(time() - sprung_at[who] < TRAP_GRACE) return;
    sprung_at[who] = time();
    hp = (int)tp->query_stats("rifts_hp");
    message("info", "A flagstone sinks under your foot with a click. Darts hiss out of the\n"
            "niches on both walls.", tp);
    tell_room(this_object(), (string)tp->query_cap_name() +
              " steps on a sinking flagstone. Darts hiss out of the niches.\n", ({ tp }));
    if(hp <= 1) {
        message("info", "The darts clatter off you harmlessly.", tp);
        return;
    }
    tp->set_stats("rifts_hp", hp - TRAP_DAMAGE < 1 ? 1 : hp - TRAP_DAMAGE);
    message("info", "Two darts find you. (" + (hp - TRAP_DAMAGE < 1 ? hp - 1 : TRAP_DAMAGE) + " hit points)", tp);
}

int cmd_search(string str) {
    if(str && strsrch(lower_case(str), "floor") == -1 && strsrch(lower_case(str), "hall") == -1 &&
       strsrch(lower_case(str), "trap") == -1 && strsrch(lower_case(str), "plate") == -1 &&
       strsrch(lower_case(str), "flagstone") == -1) return 0;
    if((int)query_property("trap_jammed")) {
        write("The pressure plate is already jammed.\n");
        return 1;
    }
    set_property("trap_jammed", 1);
    write("You find a loose flagstone wired to the niches and wedge it with a\n"
          "shard of stone. The trap is jammed, for now.\n");
    tell_room(this_object(), (string)this_player()->query_cap_name() +
              " kneels and wedges a loose flagstone.\n", ({ this_player() }));
    return 1;
}

void reset() {
    ::reset();
    remove_property("trap_jammed");
}
