/* /d/Praxis/equipment/grenades/smoke_grenade.c */
/* Smoke grenade -- area denial, no damage. */
/* grenades-20261208 (owner 2026-12-08, N2 Q2, Q7): 70 credits; fills the room with a smoke cloud for 60 seconds,
   -5 to strike with ranged weapons only. Thrown with 'throw smoke'. */

inherit "/std/Object";

void create() {
    ::create();
    set_name("smoke grenade");
    set_id( ({ "smoke grenade", "smoke", "grenade" }) );
    set_short("a smoke grenade");
    set_long(
        "A grey cylindrical smoke grenade. It fills the room with dense\n"
        "smoke for about a minute (four melees). No damage. Anyone firing a\n"
        "ranged weapon in the smoke is -5 to strike.\n"
        "Use: throw smoke");
    set_mass(400);
    set_value(70);
    set_vendor_type("weapon");
    set_property("explosive", 1);
    set_property("smoke_effect", 1);
    set_property("ranged_penalty", 5);
}
