/* /domains/Praxis/areas/splynn/catacomb_vault.c
   catacombs-20261210: the hidden vault below the Deep Tomb, opened by pushing the sarcophagus once the catacomb
   wight is gone (the same pattern as the hydra's rock and the obsidian blade, owner notes: the katana "loaded in
   the catacombs, like the obsidian blade"). The Ghostly Katana of Soul Slaying is found here now. The owner
   recalls a secret base in the catacombs; its rooms and who holds it are NEEDS OWNER VERIFICATION
   (docs/finish-list.md). */

#include <std.h>
#include <rooms.h>

#define EQ_PATH "/domains/Praxis/equipment/"

inherit ROOM;

void create() {
    ::create();
    set_property("light", 1);
    set_property("indoors", 1);
    set_short("Hidden Vault");
    set_long(
        "A small vault beneath the sarcophagus, reached by a short drop through\n"
        "the floor of the tomb. The walls are lined with the same pale mineral\n"
        "veins as the side chamber, and they glow just enough to see by.\n"
        "A stone rack is set into the far wall.\n\n"
        "The only way out is back up into the tomb.");
    set_exits( ([
        "up" : "/domains/Praxis/areas/splynn/catacomb_tomb"
    ]) );
    set_items( ([
        "rack"  : "A stone weapon rack carved from the wall.",
        "veins" : "Phosphorescent mineral veins. They give a faint, steady light."
    ]) );
}

void reset() {
    ::reset();
    if(!present("katana", this_object()))
        clone_object(EQ_PATH + "ghostly_katana.c")->move(this_object());
}
