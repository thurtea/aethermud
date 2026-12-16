/* /domains/Praxis/obj/pet_bond.c
   pets-20261122: the ownership record of one persistable pet (a hawk). The
   same mechanism as the companion token (domains/Praxis/companions/obj/
   companion_token.c): an auto-load item in the owner's normal save that brings
   the pet back about 2 seconds after login. The living pet itself is never
   saved as an item.

   Player-facing but not transferable: it is visible in the inventory ("a spare
   leather jess"), and it cannot be dropped, given, put in a container or
   stolen. It is created only by /std/rifts_pet when a listed pet gets its first
   player owner. The pet file in a saved record must be on PET_FILES; anything
   else leaves the bond inert and it removes itself. A killed pet is not
   brought back: its bond is removed when it dies. */

#include <std.h>

inherit OBJECT;

#define PET_FILES ({ "/domains/Praxis/equipment/trained_hawk", \
                     "/domains/Praxis/equipment/new_trained_hawk", \
                     "/domains/Praxis/npcs/thurtea_hawk" })
#define BOND_MSG "The jess is bound to your hawk. It stays with you."

private string  __Owner;
private string  __File;
private string  __Id;
private mapping __State;
private object  __Pet;

int persistable(string file);
object find_pet();
void rejoin();

void create() {
    ::create();
    set_name("jess");
    set_id( ({ "jess", "leather jess", "spare jess", "spare leather jess" }) );
    set_short("a spare leather jess");
    set_long(
        "A spare leather jess, the strap a falconer ties to a hawk's leg. As long\n"
        "as you keep it, your hawk knows to find you again after you have been\n"
        "away. It is bound to you and your hawk and cannot be passed on.\n");
    set_mass(0);
    set_value(0);
    set_prevent_drop(BOND_MSG);
    set_prevent_get(BOND_MSG);          /* blocks give and steal (both check get()) */
    set_prevent_put(BOND_MSG);
    set_property("no_store", 1);
    set_property("no_keep", 1);         /* never saved as an ordinary item */
}

int persistable(string file) { return member_array(file, PET_FILES) != -1; }
string query_bond_owner() { return __Owner; }
string query_bond_file() { return __File; }
string query_bond_id() { return __Id; }
object query_pet() { return (__Pet && objectp(__Pet)) ? __Pet : 0; }

/* Called by the pet itself (std/rifts_pet set_owner) for its first owner. */
int bind(object owner, object pet) {
    if(__Id || !owner || !userp(owner) || !pet) return 0;
    if(previous_object() != pet || !persistable(base_name(pet))) return 0;
    __Owner = (string)owner->query_name();
    __File = base_name(pet);
    __Id = __Owner + ":" + time() + ":" + random(1000000);
    if(!(int)pet->attach_bond(__Id, this_object())) { __Id = 0; return 0; }
    __Pet = pet;
    return 1;
}

/* ---- persistence (same scheme as the companion token) -------------------- */

mixed *query_auto_load() {
    if(!__Id || !__Owner || !__File) return 0;
    if(query_pet()) catch(__State = (mapping)__Pet->query_pet_state());
    return ({ base_name(this_object()), ({ __Owner, __File, __Id, __State }) });
}

void init_arg(mixed *args) {
    if(!pointerp(args) || sizeof(args) < 4 || !stringp(args[0]) || !stringp(args[1]) ||
       !stringp(args[2]) || !persistable(args[1])) {
        call_out("remove", 1);          /* malformed or not a listed pet: never clone it */
        return;
    }
    __Owner = args[0]; __File = args[1]; __Id = args[2];
    __State = mapp(args[3]) ? args[3] : ([]);
    call_out("rejoin", 2);
}

/* A live pet already carrying this bond id (after a reconnect it may still exist). */
object find_pet() {
    object *all;
    int i;

    if(query_pet()) return __Pet;
    all = children(__File);
    for(i = 0; i < sizeof(all); i++)
        if(all[i] && clonep(all[i]) && (string)all[i]->query_bond_id() == __Id) return all[i];
    return 0;
}

void rejoin() {
    object owner, room, pet;

    owner = environment(this_object());
    if(!owner || !userp(owner) || (string)owner->query_name() != __Owner) return;
    room = environment(owner);
    if(!room) return;
    pet = find_pet();
    if(!pet) {
        pet = new(__File);
        if(!pet) return;
        if(!(int)pet->attach_bond(__Id, this_object())) { destruct(pet); return; }
        catch(pet->restore_pet_state(__State));
    } else catch(pet->attach_bond(__Id, this_object()));
    __Pet = pet;
    if(environment(pet) != room && pet->move(room)) return;
    pet->set_owner(owner);
    tell_object(owner, capitalize((string)pet->query_short()) + " finds you again.\n");
}

/* Called by the pet when it leaves the world. */
void pet_gone(int died) {
    object owner;

    if(previous_object() != __Pet) return;
    if(query_pet()) __State = (mapping)__Pet->query_pet_state();
    __Pet = 0;
    if(!died) return;
    owner = environment(this_object());
    if(owner && userp(owner)) tell_object(owner, "Your hawk is dead. It will not come back.\n");
    __Id = 0;                            /* nothing left to restore */
    call_out("remove", 0);
}

/* The owner left the world (quit, link loss destructs): take the pet out too,
   so no ownerless hawk is left behind. Its state was saved with the owner. */
int remove() {
    object p;

    p = query_pet();
    __Pet = 0;
    if(p) catch(p->remove());
    return ::remove();
}
