/* /domains/Praxis/equipment/clothing/ring.c
   Basic clothing/accessory example (2026-11-16). Separate wear slot.
   Cosmetic: no capacity fields and not body armor, so it never absorbs
   body hits (see daemon/rifts_combat.c is_body_armor). */

inherit "/std/armour";

void create() {
    ::create();
    set_name("ring");
    set_id( ({ "ring", "steel ring", "band" }) );
    set_short("a plain steel ring");
    set_long(
        "A simple band of brushed steel. Decorative only.\n"
        "Wear it on a hand: wear ring on left hand / right hand.\n");
    set_type("ring");
    set_limbs( ({ ({ "left hand", "right hand" }) }) );
    set_ac(0);
    set_property("rifts_slot", "finger");
    set_mass(5);
    set_value(25);
}
