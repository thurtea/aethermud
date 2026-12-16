// /std/rifts_pet.c
// Base pet object.  Follows player between rooms.  Has a hunger level.
// Override set_pet_name(), set_hunger_max(), etc. in subclasses.

#include <std.h>
#include <daemons.h>
#include <move.h>

inherit MONSTER;

#define HAWK_SAY_DELAY 2
/* pets-20261122: an owned pet of a listed file keeps an ownership record in
   its owner's save through a bound jess (/domains/Praxis/obj/pet_bond). */
#define BOND_FILE "/domains/Praxis/obj/pet_bond"

void sync_hawk_position(int just_followed);
void set_stay_mode(int v);
varargs void hawk_say_and_queue(string str, string callback, mixed extra);

private string __pet_name;
private int    __hunger;
private int    __hunger_max;
private object __owner;
private int    __stay_mode;
private string __bond_id;      /* set once, by the bond only */
private object __bond;
private string __bond_owner;  /* name of the bond's owner: the only player who may own it */
private int    __dying;

void create() {
    ::create();
    __pet_name   = "pet";
    __hunger     = 0;
    __hunger_max = 100;
    __owner      = 0;
    __stay_mode  = 0;
    set_aggressive(0);
    set_moving(0);
}

string query_pet_name()  { return __pet_name; }
int query_hunger()       { return __hunger; }
int query_hunger_max()   { return __hunger_max; }
object query_owner()     { return __owner; }
int query_stay_mode()    { return __stay_mode; }

void set_pet_name(string n)  { __pet_name  = n; }
void set_hunger(int v)       { __hunger    = v; }
void set_hunger_max(int v)   { __hunger_max = v; }
void set_owner(object o) {
    object b;

    /* A bonded pet belongs to its bond's owner only: no other player can take
       it over (this also covers the personal hawk's name-based rebind). */
    if(o && userp(o) && __bond_id && __bond_owner &&
       (string)o->query_name() != __bond_owner) return;
    __owner = o;
    set_heart_beat(1);
    /* First owner of a persistable pet: give the owner its bond. Later
       set_owner calls (re-binding after login) never create a second one. */
    if(o && userp(o) && !__bond_id &&
       (int)BOND_FILE->persistable(base_name(this_object()))) {
        b = new(BOND_FILE);
        if(!b || !(int)b->bind(o, this_object()) || b->move(o)) {
            if(b) destruct(b);
            __bond_id = 0; __bond = 0;
        }
    }
}

/* Only a bond object may attach itself, and only once. */
int attach_bond(string id, object b) {
    if(!previous_object() || base_name(previous_object()) != BOND_FILE) return 0;
    if(__bond_id && __bond_id != id) return 0;
    __bond_id = id; __bond = b;
    __bond_owner = (string)b->query_bond_owner();
    return 1;
}
string query_bond_id() { return __bond_id; }

/* State kept in the ownership record (supported fields only). */
mapping query_pet_state() {
    mapping m;

    m = ([ "hunger" : __hunger, "stay" : __stay_mode,
           "released" : (int)query_property("hawk_released"),
           "perched" : (int)query_property("hawk_perched") ]);
    if(function_exists("query_falconry_skill", this_object()))
        m["falconry"] = (int)this_object()->query_falconry_skill();
    return m;
}

void restore_pet_state(mapping m) {
    if(!previous_object() || base_name(previous_object()) != BOND_FILE) return;
    if(!mapp(m)) return;
    if(intp(m["hunger"])) __hunger = m["hunger"];
    if(intp(m["released"])) set_property("hawk_released", m["released"]);
    if(intp(m["perched"])) set_property("hawk_perched", m["perched"]);
    if(intp(m["falconry"]) && function_exists("set_falconry_skill", this_object()))
        this_object()->set_falconry_skill(m["falconry"]);
    if(intp(m["stay"])) set_stay_mode(m["stay"]);
}

/* A killed pet stays dead: its bond is told, so it is never recreated. */
void die(object ob) {
    __dying = 1;
    ::die(ob);
}

int remove() {
    if(__bond && objectp(__bond)) catch(__bond->pet_gone(__dying));
    return ::remove();
}

void set_stay_mode(int v) {
    __stay_mode = v;
    sync_hawk_position(0);
}

int test_heart() {
    if(__owner && objectp(__owner)) return 1;
    return ::test_heart();
}

void sync_hawk_position(int just_followed) {
    string pos;

    if(!(int)query_property("is_hawk")) return;

    if(__stay_mode) {
        pos = "is perched nearby.";
    } else if(just_followed || (int)query_property("hawk_released")) {
        pos = "is circling overhead.";
    } else if((int)query_property("hawk_perched")) {
        pos = "is perched nearby.";
    } else {
        pos = "is circling overhead.";
    }

    set_property("default_position", pos);
    set_property("position_str", pos);
}

int move(mixed dest) {
    object d;
    int result;

    /* A living pet never becomes corpse loot, whichever death code moves the
       owner's inventory: a move into any corpse is refused, so a carried pet
       stays with its owner. */
    d = objectp(dest) ? dest : (stringp(dest) ? find_object(dest) : 0);
    if(d && (int)d->query_property("is_corpse")) return MOVE_NOT_ALLOWED;
    result = ::move(dest);
    if(result == MOVE_OK && (int)query_property("is_hawk"))
        sync_hawk_position(0);
    return result;
}

varargs void hawk_say_and_queue(string str, string callback, mixed extra) {
    catch("/cmds/mortal/_say"->cmd_say(str));
    if(extra)
        call_out(callback, HAWK_SAY_DELAY, extra);
    else
        call_out(callback, HAWK_SAY_DELAY);
}

/* hawkrole (owner 2026-12-02): a pet eats only the corpse of something its owner killed (std/monster.c sets
   killed_by, also for a kill by the owner's companion), and leaves the gear on the ground first. A player's
   corpse never carries killed_by, so it is never eaten. */
void eat_from_room() {
    object env;
    object *inv;
    object *gear;
    string owner_name;
    int i, j;

    if(!__owner || !objectp(__owner)) return;
    owner_name = (string)__owner->query_name();
    env = environment(this_object());
    if(env && living(env))
        env = environment(__owner);
    if(!env) return;

    inv = all_inventory(env);
    i   = sizeof(inv);
    while(i--) {
        if(!(int)inv[i]->query_property("is_corpse")) continue;
        if(base_name(inv[i]) == "/std/rifts_corpse") continue;
        if((string)inv[i]->query_property("killed_by") != owner_name) continue;
        gear = all_inventory(inv[i]);
        for(j = 0; j < sizeof(gear); j++)
            if(gear[j]) gear[j]->move(env);
        tell_room(env,
            capitalize((string)query_pet_name()) + " drops onto " +
            (string)inv[i]->query_short() + ", scatters its belongings and tears into it hungrily.\n");
        inv[i]->remove();
        if(inv[i]) destruct(inv[i]);
        __hunger = 0;
        return;
    }
}

void follow_owner() {
    object owner;
    object owner_room;
    object my_room;

    if(__stay_mode) return;
    owner = __owner;
    if(!owner || !objectp(owner)) return;
    owner_room = environment(owner);
    my_room    = environment(this_object());
    if(!owner_room || !my_room) return;
    if(owner_room == my_room) return;
    move(owner_room);
    sync_hawk_position(1);
    tell_room(owner_room,
        capitalize((string)query_pet_name()) + " arrives, following " +
        (string)owner->query_cap_name() + ".\n",
        ({ this_object() }));
}
