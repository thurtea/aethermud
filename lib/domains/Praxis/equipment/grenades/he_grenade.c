/* /d/Praxis/equipment/grenades/he_grenade.c */
/* High explosive grenade -- Mega-Damage explosive. */
/* grenades-20261208 (owner 2026-12-08, N2 Q1-Q2): 3D6 M.D., 200 credits. Thrown with 'throw'. */

inherit "/std/Object";

void create() {
    ::create();
    set_name("high explosive grenade");
    set_id( ({ "high explosive grenade", "he grenade", "grenade" }) );
    set_short("a high explosive grenade");
    set_long(
        "A high explosive grenade, olive drab with a red band around the\n"
        "fuse. The blast fills the room: the target takes the full force and\n"
        "everyone else nearby takes half. Damage: 3D6 M.D.\n"
        "Use: throw grenade at <target>");
    set_mass(450);
    set_value(200);
    set_vendor_type("weapon");
    set_property("explosive", 1);
    set_property("mdc_explosive", 1);
    set_property("damage_type", "MDC");
    set_property("blast_damage", "3d6");
}
