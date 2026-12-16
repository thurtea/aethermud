// /d/Praxis/areas/splynn/catacomb_chamber.c
// Catacomb side chamber.
// catacombs-20261210: the ghostly katana now lies in the hidden vault below the Deep Tomb (catacomb_vault.c),
// found like the obsidian blade; the pedestal here is empty.

#include <std.h>
#include <rooms.h>

inherit ROOM;

void create() {
    ::create();
    set_property("light", 1);
    set_property("indoors", 1);
    set_short("Catacomb Side Chamber");
    set_long(
        "The hall opens into a wider chamber with a vaulted ceiling.\n"
        "Unlike the hall, this room has a faint phosphorescent glow coming\n"
        "from mineral veins in the stone. It is just enough light to see by.\n\n"
        "In the center of the chamber, a stone pedestal rises from the floor.\n"
        "Its top is empty, worn smooth where something once rested, and a\n"
        "faint shimmer of cold light still hangs above it.");
    set_exits( ([
        "north" : "/domains/Praxis/areas/splynn/catacomb_hall",
        "south" : "/domains/Praxis/areas/splynn/catacomb_tomb"
    ]) );
    set_listen("default",
        "A faint resonance, as if the stone itself is vibrating at a\n"
        "frequency just below hearing. It changes pitch when you move.");
    set_smell("default",
        "Cold mineral stone and something faintly electric above the pedestal.");
    set_items( ([
        "pedestal" : "A stone pedestal carved from the chamber floor. The same\n"
                     "construction as the rest of the complex. Old. Deliberate.",
        "glow" : "Phosphorescent mineral veins in the stone provide just enough\n"
                     "light to see clearly. They have been glowing for a long time.",
        "shimmer" : "Cold light above the empty pedestal. Not magical, exactly.\n"
                     "Dimensional. Whatever rested here was moved somewhere deeper.",
        "vault" : "The ceiling is vaulted stone with the same carved figures\n"
                     "as the hall, but here they are all oriented toward the pedestal."
    ]) );
}

