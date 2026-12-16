/* /domains/Praxis/equipment/clothing/goggles.c
   Basic clothing/accessory example (2026-11-16). Separate wear slot.
   Cosmetic: no capacity fields and not body armor, so it never absorbs
   body hits (see daemon/rifts_combat.c is_body_armor). */

inherit "/std/armour";

void create() {
    ::create();
    set_name("goggles");
    set_id( ({ "goggles", "dust goggles" }) );
    set_short("a pair of dust goggles");
    set_long(
        "Scratched polymer goggles on an elastic strap. They keep grit\n"
        "out of your eyes. Not armor.\n");
    set_type("goggles");
    set_limbs( ({ "head" }) );
    set_ac(0);
    set_property("rifts_slot", "eyes");
    set_mass(30);
    set_value(25);
}
