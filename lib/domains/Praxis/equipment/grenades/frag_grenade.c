/* /d/Praxis/equipment/grenades/frag_grenade.c */
/* Fragmentation grenade -- Mega-Damage explosive. */
/* grenades-20261208 (owner 2026-12-08, N2 Q1-Q2): 2D6 M.D., 250 credits. Thrown with 'throw'. */

inherit "/std/Object";

void create() {
    ::create();
    set_name("fragmentation grenade");
    set_id( ({ "fragmentation grenade", "frag grenade", "grenade", "frag" }) );
    set_short("a fragmentation grenade");
    set_long(
        "A fragmentation grenade with a pin-and-lever fuse. Green anodized\n"
        "body with a yellow band marking the explosive fill. The blast fills\n"
        "the room: the target takes the full force and everyone else nearby\n"
        "takes half. Damage: 2D6 M.D.\n"
        "Use: throw grenade at <target>");
    set_mass(450);
    set_value(250);
    set_vendor_type("weapon");
    set_property("explosive", 1);
    set_property("mdc_explosive", 1);
    set_property("damage_type", "MDC");
    set_property("blast_damage", "2d6");
}
