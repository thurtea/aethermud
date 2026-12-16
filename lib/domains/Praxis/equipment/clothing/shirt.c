/* /domains/Praxis/equipment/clothing/shirt.c
   Basic clothing/accessory example (2026-11-16). Separate wear slot.
   Cosmetic: no capacity fields and not body armor, so it never absorbs
   body hits (see daemon/rifts_combat.c is_body_armor). */

inherit "/std/armour";

void create() {
    ::create();
    set_name("shirt");
    set_id( ({ "shirt", "work shirt", "clothing" }) );
    set_short("a plain work shirt");
    set_long(
        "A faded cotton work shirt, patched at the elbows. Comfortable,\n"
        "cheap, and offers no real protection.\n");
    set_type("shirt");
    set_limbs( ({ "torso" }) );
    set_ac(0);
    set_property("rifts_slot", "shirt");
    set_mass(50);
    set_value(15);
}
