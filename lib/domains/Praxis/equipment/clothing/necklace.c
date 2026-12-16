/* /domains/Praxis/equipment/clothing/necklace.c
   Basic clothing/accessory example (2026-11-16). Separate wear slot.
   Cosmetic: no capacity fields and not body armor, so it never absorbs
   body hits (see daemon/rifts_combat.c is_body_armor). */

inherit "/std/armour";

void create() {
    ::create();
    set_name("necklace");
    set_id( ({ "necklace", "chain", "chain necklace" }) );
    set_short("a thin chain necklace");
    set_long(
        "A thin chain of tarnished silver with a small charm. Purely\n"
        "decorative.\n");
    set_type("necklace");
    set_limbs( ({ "head" }) );
    set_ac(0);
    set_property("rifts_slot", "neck");
    set_mass(10);
    set_value(30);
}
