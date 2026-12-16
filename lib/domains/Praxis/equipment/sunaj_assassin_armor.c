/* /domains/Praxis/equipment/sunaj_assassin_armor.c
 * Sunaj Assassin armor: light dark Atlantean combat armor for the Order of
 * Aerihman. Early-game MDC armor, deliberately lighter than infantry plate.
 * Granted once through the Sunaj starting kit (clan aerihman).
 */

inherit "/std/armour";

void create() {
    ::create();
    set_name("Sunaj Assassin armor");
    set_id( ({ "sunaj assassin armor", "sunaj armor", "assassin armor",
               "dark armor", "armor" }) );
    set_short("a suit of Sunaj Assassin armor");
    set_long(
        "Layered plates of lightless black alloy, cut close to the body and "
        "scored with faint Atlantean glyphs that drink the light instead of "
        "reflecting it. The joints are padded in oiled cloth so nothing "
        "clinks when the wearer moves. It was made for killing quietly, not "
        "for standing in the open.\n"
        "Light MDC armor. MDC: 40. Armor Rating 11.");
    set_mass(1200);
    set_value(3000);
    set_type("body armour");
    set_limbs( ({ "torso", "left arm", "right arm", "left leg", "right leg" }) );
    set_ac(4);
    set_property("rifts_slot", "armor");
    set_property("mdc_armor", 1);
    set_property("armor_mdc", 40);
    set_property("current_armor_mdc", 40);
    set_property("armor_ar", 11);
    set_property("sunaj_armor", 1);
}
