/* /domains/Praxis/companions/mara.c
   Mara Vey: the first companion (V1). Original character: a human
   wilderness scout and guide-for-hire from the Praxis outskirts. */

#include <std.h>

inherit "/std/companion";

void create() {
    ::create();
    set_name("mara");
    set_id( ({ "mara", "mara vey", "vey", "scout", "companion" }) );
    set_short("Mara Vey, a wilderness scout");
    set_long(
        "A lean woman in patched trail leathers, a coil of rope over one\n"
        "shoulder and a vibro-knife at her hip. Her eyes keep moving: the\n"
        "doorway, the corners, the people. She guides travelers through the\n"
        "wilds outside Praxis for pay, and right now she is traveling with you.");
    set_gender("female");
    set_race("human");
    set_body_type("human");
    set_class("wilderness scout");
    set_level(2);
    set_alignment(200);

    set_stats("IQ", 11);
    set_stats("ME", 12);
    set_stats("MA", 10);
    set_stats("PS", 13);
    set_stats("PP", 14);
    set_stats("PE", 13);
    set_stats("PB", 11);
    set_stats("Spd", 15);
    set_stats("MDC", 40);
    set_stats("max_MDC", 40);
    /* SDC weapons reach SDC, then HP (rifts_combat SDC path). */
    set_stats("SDC", 40);
    set_stats("max_SDC", 40);
    set_stats("rifts_hp", 30);
    set_stats("max_rifts_hp", 30);

    setenv("rifts_occ", "wilderness scout");
    set_property("position_str", "is keeping watch nearby.");
    set_hp(60);
    set_sp(60);
}

/* Her weapon: a vibro-knife (1d6 MD), wielded once she is in a room. */
void arm_companion() {
    object knife;

    if(!environment(this_object())) return;
    knife = present("vibro-knife", this_object());
    if(!knife) {
        knife = new("/domains/Praxis/equipment/vibro_knife");
        if(knife->move(this_object())) {
            knife->remove();
            return;
        }
    }
    if(!knife->query_wielded())
        force_me("wield vibro-knife in right hand");
}
