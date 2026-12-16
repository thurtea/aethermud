/* /daemon/eclip_d.c
   One charge interface for energy clips and the weapons they recharge
   (eclip-20261121).

   Equipment model (existing code, kept): a weapon holds its own charge in
   its "current_ammo" property, up to its "ammo_max" (the weapons set both in
   create()). A clip is never inside the weapon. Reload moves charge from a
   carried clip into the weapon; unload moves the weapon's charge back into a
   carried clip. Charge is only moved, never created or destroyed, and the
   clip object always stays with the player (empty clips can be recharged).

   Clip charge lives in "ammo_count" (capacity "ammo_max", type "ammo_type").
   The Kittani exotic clip used "clip_charges" before this change; a clip
   that still has it (an object made before the update) is converted once,
   keeping its charge. */

#define DEFAULT_TYPE "e_clip"
#define DEFAULT_WEAPON_MAX 30

int is_clip(object ob) { return ob && (int)ob->query_property("e_clip"); }

/* Convert legacy properties in place. Never changes the amount of charge. */
void normalize(object clip) {
    mapping props;
    int c;

    if(!is_clip(clip)) return;
    props = (mapping)clip->query_properties();
    if(!mapp(props)) return;
    if(!undefinedp(props["clip_charges"])) {
        c = intp(props["clip_charges"]) ? props["clip_charges"] : 0;
        if(undefinedp(props["ammo_count"])) clip->set_property("ammo_count", c);
        if(!(int)clip->query_property("ammo_max"))
            clip->set_property("ammo_max", c > 0 ? c : 60);
        clip->remove_property("clip_charges");
    }
    if(!stringp(clip->query_property("ammo_type")))
        clip->set_property("ammo_type", DEFAULT_TYPE);
}

int query_capacity(object clip) {
    int m;

    if(!is_clip(clip)) return 0;
    normalize(clip);
    m = (int)clip->query_property("ammo_max");
    return m > 0 ? m : 30;
}

int query_charge(object clip) {
    int c;

    if(!is_clip(clip)) return 0;
    normalize(clip);
    c = (int)clip->query_property("ammo_count");
    return c > 0 ? c : 0;
}

void set_charge(object clip, int n) {
    int cap;

    if(!is_clip(clip)) return;
    cap = query_capacity(clip);
    if(n < 0) n = 0;
    if(n > cap) n = cap;
    clip->set_property("ammo_count", n);
}

string query_type(object ob) {
    mixed t;

    if(!ob) return 0;
    if(is_clip(ob)) normalize(ob);
    t = ob->query_property("ammo_type");
    return stringp(t) ? t : 0;
}

/* Weapons that use clips: ranged, with an ammo type. */
int uses_clips(object weapon) {
    return weapon && (int)weapon->query_property("ranged") && stringp(query_type(weapon));
}

int compatible(object weapon, object clip) {
    return uses_clips(weapon) && is_clip(clip) && query_type(weapon) == query_type(clip);
}

int query_weapon_capacity(object weapon) {
    int m;

    if(!weapon) return 0;
    m = (int)weapon->query_property("ammo_max");
    return m > 0 ? m : DEFAULT_WEAPON_MAX;
}

int query_loaded(object weapon) {
    int c;

    if(!weapon) return 0;
    c = (int)weapon->query_property("current_ammo");
    return c > 0 ? c : 0;
}

/* Move up to the weapon's free space from clip to weapon. Returns shots moved. */
int load_from(object weapon, object clip) {
    int space, have, n;

    if(!compatible(weapon, clip)) return 0;
    space = query_weapon_capacity(weapon) - query_loaded(weapon);
    have = query_charge(clip);
    n = space < have ? space : have;
    if(n <= 0) return 0;
    set_charge(clip, have - n);
    weapon->set_property("current_ammo", query_loaded(weapon) + n);
    return n;
}

/* Move up to the clip's free space from weapon to clip. Returns shots moved. */
int unload_into(object weapon, object clip) {
    int space, have, n;

    if(!compatible(weapon, clip)) return 0;
    space = query_capacity(clip) - query_charge(clip);
    have = query_loaded(weapon);
    n = space < have ? space : have;
    if(n <= 0) return 0;
    weapon->set_property("current_ammo", have - n);
    set_charge(clip, query_charge(clip) + n);
    return n;
}

/* Saved object state (std/user/autosave.c record field 7). */
mapping clip_state(object clip) { return ([ "charge": query_charge(clip) ]); }

void restore_clip_state(object clip, mixed st) {
    if(!is_clip(clip) || !mapp(st) || !intp(st["charge"])) return;
    set_charge(clip, st["charge"]);
}

mapping weapon_state(object weapon) { return ([ "loaded": query_loaded(weapon) ]); }

void restore_weapon_state(object weapon, mixed st) {
    int n, cap;

    if(!weapon || !mapp(st) || !intp(st["loaded"])) return;
    n = st["loaded"];
    cap = query_weapon_capacity(weapon);
    if(n < 0) n = 0;
    if(n > cap) n = cap;
    weapon->set_property("current_ammo", n);
}
