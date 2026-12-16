/* /domains/newcamelot/equipment/garden_necklace.c
   gardenbase-20261210 (owner default 2026-12-10, from the owner's recollection: "the garden had a fountain you
   could enter if you were wearing the right necklace"). The necklace's real name and where it was found are not
   recalled (NEEDS OWNER VERIFICATION, docs/finish-list.md); default: a magic bush of the court garden may carry it
   ("some say the gardens are alive"). Same cosmetic wear slot as the basic necklace. */

inherit "/domains/Praxis/equipment/clothing/necklace";

void create() {
    ::create();
    set_name("silver leaf necklace");
    set_id( ({ "necklace", "silver leaf necklace", "leaf necklace", "garden necklace" }) );
    set_short("a silver leaf necklace");
    set_long(
        "A thin chain with a single charm: a leaf of the same shimmering silver\n"
        "as the leaves of the court garden's thornbushes. It is faintly warm.\n");
    set_property("camelot_garden_key", 1);
    set_value(30);
}
