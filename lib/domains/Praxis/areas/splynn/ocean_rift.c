// /domains/Praxis/areas/splynn/ocean_rift.c
// The ocean rift off the Splynn coast.
// The Sword of Atlantis spawns here once.

#include <std.h>
#include <rooms.h>
#include <daemons.h>

#define EQ_PATH "/domains/Praxis/equipment/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_property("water", 1);
    set_property("rest_allowed", 0);
    set_short("Ocean Rift");
    set_long(
        "The grey Atlantic drops away here into a dimensional rift that opens\n"
        "in the ocean floor. Dimensional energy warps the water into unnatural\n"
        "shapes: spirals and edges where no liquid should hold a form.\n\n"
        "The rift glows faintly blue and gold at its edges, colors that belong\n"
        "to no natural phenomenon. In the depths of the rift, partially visible\n"
        "through the energized water, the outline of something ancient and huge\n"
        "suggests an Atlantean ruin far below the surface.\n\n"
        "A weapon rests on a natural stone shelf at the rift's edge, untouched\n"
        "by the dimensional energies. It glows with its own light.");
    set_exits( ([
        "south" : "/domains/Praxis/areas/splynn/splynn_docks",
        "down"  : "/domains/Praxis/areas/splynn/ocean/ocean_rift_shallows"
    ]) );
    set_listen("default",
        "The low resonant hum of dimensional energy and the muffled roar of\n"
        "the Atlantic pressing against something that should not be there.");
    set_smell("default",
        "Salt water, ozone from the dimensional energy, and something ancient\n"
        "that predates the Rifts by thousands of years.");
    set_items( ([
        "rift"   : "A dimensional rift opening in the ocean floor. The edges pulse\n"
                   "with blue and gold energy. Looking directly into it is unwise.",
        "water"  : "The Atlantic, warped by dimensional energies into shapes it\n"
                   "should not hold. The water is cold and dense with salt.",
        "ruin"   : "Visible deep below through the rift: Atlantean stonework.\n"
                   "Architecture from before the Rifts, or during, or after.\n"
                   "Time does not work normally near dimensional openings.",
        "shelf"  : "A natural stone shelf at the rift's edge. The only stable\n"
                   "surface. Something has been placed here deliberately.",
        "glow"   : "Blue and gold light from the rift edges and the sword.\n"
                   "The colors are the same: whatever made the sword and whatever\n"
                   "made the rift are connected."
    ]) );
}

/* splynnquest-20261210: arriving counts for Rocky's Talisman before anything here can attack; nothing needs
   killing, so a quester can leave south at once. */
void init() {
    object tp;
    ::init();
    tp = this_player();
    if(!tp || !userp(tp)) return;
    if(!(int)QUEST_D->is_quest_active(tp, "rocky_talisman")) return;
    if((int)QUEST_D->is_objective_complete(tp, "rocky_talisman", "ocean_rift_seen")) return;
    QUEST_D->advance_quest(tp, "rocky_talisman", "ocean_rift_seen");
    message("info", "[Quest] You have seen the Sword of Atlantis in the ocean rift. You need not fight "
            "here: go back south and tell Rocky you are done.", tp);
}

void reset() {
    ::reset();
    if(!present("sword of atlantis", this_object()))
        clone_object(EQ_PATH + "sword_of_atlantis.c")->move(this_object());
    if(!present("sea serpent", this_object()))
        clone_object("/domains/Praxis/monsters/sea_serpent")->move(this_object());
    if(!present("atlantean guardian", this_object()) && random(2))
        clone_object("/domains/Praxis/monsters/atlantean_guardian")->move(this_object());
}
