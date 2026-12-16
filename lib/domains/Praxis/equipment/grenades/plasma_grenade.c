/* /d/Praxis/equipment/grenades/plasma_grenade.c */
/* Coalition-issue plasma grenade -- Mega-Damage explosive. */
/* grenades-20261208 (owner 2026-12-08, N2 Q1-Q2): 5D6 M.D., 350 credits. Thrown with 'throw'. */

inherit "/std/Object";

void create() {
    ::create();
    set_name("plasma grenade");
    set_id( ({ "plasma grenade", "grenade", "plasma", "mdc grenade" }) );
    set_short("a plasma grenade");
    set_long(
        "A Coalition-issue plasma grenade, matte black with a red indicator\n"
        "band. The superheated plasma burst fills the room: the target takes\n"
        "the full force and everyone else nearby takes half. Damage: 5D6 M.D.\n"
        "Use: throw grenade at <target>");
    set_mass(450);
    set_value(350);
    set_vendor_type("weapon");
    set_property("explosive", 1);
    set_property("mdc_explosive", 1);
    set_property("damage_type", "MDC");
    set_property("blast_damage", "5d6");
}
