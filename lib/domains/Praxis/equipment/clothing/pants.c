/* /domains/Praxis/equipment/clothing/pants.c
   Basic clothing/accessory example (2026-11-16). Separate wear slot.
   Cosmetic: no capacity fields and not body armor, so it never absorbs
   body hits (see daemon/rifts_combat.c is_body_armor). */

inherit "/std/armour";

void create() {
    ::create();
    set_name("pants");
    set_id( ({ "pants", "cargo pants", "trousers", "clothing" }) );
    set_short("a pair of cargo pants");
    set_long(
        "Durable canvas cargo pants with deep pockets. Everyday wear,\n"
        "not armor.\n");
    set_type("pants");
    set_limbs( ({ "left leg", "right leg" }) );
    set_ac(0);
    set_property("rifts_slot", "legs");
    set_mass(80);
    set_value(20);
}
