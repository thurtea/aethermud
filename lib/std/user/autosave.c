/*    /std/user/autosave.c 
 *    from Nightmare IV 
 *    object to save a player to file 
 *    created by Descartes of Borg 940216 
 */ 
 
#include <config.h> 
#include <dirs.h>
#include <privs.h>
#include <security.h>
#include <daemons.h>
#include "autosave.h"
 
private mixed *__AutoLoad; 
private int __ItemsValue; 
/* Rifts: ordinary carried items persist across logins (added 2026-11-13).
   Each entry: ({ file, worn, wielded, armor_mdc, contents,
                  armor_sdc, armor_broken, object_state }); fields 5-6
   appended 2026-11-16 and 7 on 2026-11-16; all optional when loading
   older saves. object_state must be non-zero (e.g. a mapping) to restore. */
private mixed *__KeptItems;
/* Items that could not be put back into the character (or into one of its
   containers) at login because they no longer fit. Each entry is the same
   saved record as __KeptItems, so damage, armor state, object state and
   contents are kept. They are never dropped on the floor or recreated from
   defaults; 'collect' (/cmds/mortal/_collect) returns them.
   (release-20261121) */
private mixed *__HeldItems;
/* Kept items that sat deeper than RIFTS_SAVE_LEVELS containers at the last
   save. Each entry is a full saved record (its own contents included). At
   login they are moved to __HeldItems, the character is told, and 'collect'
   returns them; they are never dropped or recreated from defaults.
   Rewritten at every save from the current inventory, so each object is
   saved exactly once: in place (__KeptItems) or here. (nesting-20261122) */
private mixed *__DeepItems;

/* Object levels saved in place below the character (a carried item is
   level 1, its contents level 2, ...). Deeper contents are saved as
   __DeepItems records, not lost. */
#define RIFTS_SAVE_LEVELS 6
/* Most objects saved per character, all levels together. Objects past this
   are not saved; the character is warned at every save and it is logged. */
#define RIFTS_SAVE_MAX_ITEMS 500

/* One packing pass (rifts_pack_all): objects saved, in pre-order. */
static object *__PackObs;
static mixed *__PackDeep;
static int __PackSkipped;
/* Objects cloned during one unpack pass (setup or collect). */
static int __UnpackCount;

static int rifts_keep_item(object ob);
static mixed *rifts_pack_all(object *inv);
static mixed *rifts_pack_items(object *obs, int depth);
static object *rifts_unpack_items(mixed *list, object dest, int depth);
static object rifts_make_item(mixed rec);
void rifts_reequip(object *equip);
static private int __LastSave; 
/* lives-20261122: object properties (std/Object.c __Properties) are static and
   never saved. These player properties must survive logout, so pre_save()
   copies them here and restore_player() puts them back. Nothing else is
   added: in particular permanently_dead is NOT persisted by this change. */
/* death-20261122 adds the recovery state and the scars (/daemon/death_d). */
/* defects-20261129 design 3 (owner approved 2026-11-29): pending_skill_slots
   persists, so unspent slots survive logout. */
#define RIFTS_SAVED_PROPS ({ "rifts_lives", "rifts_lives_initted", "rifts_lives_paid_level", \
    "rifts_recovery_step", "rifts_recovery_room", "rifts_recovery_vamp", "rifts_scars", \
    "pending_skill_slots" })
private mapping __RiftsSavedProps;
 
void convert_auto();

void create() { 
    __AutoLoad = ({}); 
    __ItemsValue = 0; 
    __KeptItems = ({});
    __HeldItems = ({});
    __DeepItems = ({});
    __PackObs = ({});
    __PackDeep = ({});
    __LastSave = time(); 
} 

/* Should this carried object be saved with the player? */
static int rifts_keep_item(object ob) {
    string file;

    if(!ob || living(ob)) return 0;
    if((int)ob->is_germ()) return 0;
    if(ob->query_auto_load()) return 0;
    if(ob->query_property("no_keep")) return 0;
    if(ob->query_property("is_vehicle")) return 0;
    file = base_name(ob);
    if(!file || file == "" || file == "/std/obj/coins") return 0;
    if(file == "/std/obj/dim_pocket_bag") return 0;
    if(file_size(file + ".c") <= 0) return 0;
    return 1;
}

/* depth: 0 for carried items. Contents of an item at the last saved level
   are packed as separate __PackDeep records (depth starts again at 0), so
   nothing kept is dropped; the depth and the item budget bound the walk. */
static mixed *rifts_pack_items(object *obs, int depth) {
    mixed *out, *inner;
    mixed st;
    int i, worn, wielded;

    out = ({});
    if(!obs) return out;
    for(i = 0; i < sizeof(obs); i++) {
        if(!rifts_keep_item(obs[i])) continue;
        if(sizeof(__PackObs) >= RIFTS_SAVE_MAX_ITEMS) {
            __PackSkipped++;
            continue;
        }
        __PackObs += ({ obs[i] });
        worn = ((int)obs[i]->is_armour() && obs[i]->query_worn()) ? 1 : 0;
        wielded = ((int)obs[i]->is_weapon() && obs[i]->query_wielded()) ? 1 : 0;
        /* Record layout (append-only; never reorder):
           [0] file [1] worn [2] wielded [3] current_armor_mdc [4] contents
           [5] current_armor_sdc (added 2026-11-16)
           [6] armor_broken      (added 2026-11-16)
           [7] object state: query_save_state() of objects that define it,
               else 0 (added 2026-11-16; e.g. talisman charge)
           Old shorter records still load; missing fields default to 0. */
        st = 0;
        if(function_exists("query_save_state", obs[i]))
            catch(st = obs[i]->query_save_state());
        if(depth + 1 < RIFTS_SAVE_LEVELS)
            inner = rifts_pack_items(all_inventory(obs[i]), depth + 1);
        else {
            inner = ({});
            __PackDeep += rifts_pack_items(all_inventory(obs[i]), 0);
        }
        out += ({ ({ base_name(obs[i]), worn, wielded,
            (int)obs[i]->query_property("current_armor_mdc"),
            inner,
            (int)obs[i]->query_property("current_armor_sdc"),
            (int)obs[i]->query_property("armor_broken"),
            st }) });
    }
    return out;
}

/* One full pass over the character's inventory. Sets __PackObs (every
   object saved), __PackDeep and __PackSkipped; returns the in-place records. */
static mixed *rifts_pack_all(object *inv) {
    __PackObs = ({});
    __PackDeep = ({});
    __PackSkipped = 0;
    return rifts_pack_items(inv, 0);
}

/* Clone one saved record and apply its saved state (not its contents). */
static object rifts_make_item(mixed rec) {
    object ob;

    if(!pointerp(rec) || sizeof(rec) < 5 || !stringp(rec[0])) return 0;
    ob = 0;
    catch(ob = new(rec[0]));
    if(!ob) return 0;
    if(intp(rec[3]) && rec[3] > 0)
        ob->set_property("current_armor_mdc", rec[3]);
    if(sizeof(rec) > 5 && intp(rec[5]) && rec[5] > 0)
        ob->set_property("current_armor_sdc", rec[5]);
    if(sizeof(rec) > 6 && intp(rec[6]) && rec[6])
        catch(RIFTS_COMBAT_D->break_armor(ob, 0));
    if(sizeof(rec) > 7 && rec[7] && function_exists("restore_save_state", ob))
        catch(ob->restore_save_state(rec[7]));
    return ob;
}

/* Keep a saved record for the character instead of an object that does not
   fit. The worn/wielded flags are cleared: a held item is not equipped. */
static void rifts_hold_record(mixed rec) {
    mixed r;

    if(!pointerp(__HeldItems)) __HeldItems = ({});
    r = copy(rec);
    if(sizeof(r) > 2) { r[1] = 0; r[2] = 0; }
    __HeldItems += ({ r });
}

static object *rifts_unpack_items(mixed *list, object dest, int depth) {
    object ob;
    object *equip;
    int i;

    equip = ({});
    if(!pointerp(list) || !dest) return equip;
    for(i = 0; i < sizeof(list); i++) {
        if(!pointerp(list[i]) || sizeof(list[i]) < 5) continue;
        if(!stringp(list[i][0])) continue;
        /* Deeper than the format, or past the item budget (damaged or
           hand-edited data): keep the record, do not clone it. */
        if(depth >= RIFTS_SAVE_LEVELS || __UnpackCount >= RIFTS_SAVE_MAX_ITEMS) {
            rifts_hold_record(list[i]);
            continue;
        }
        __UnpackCount++;
        ob = rifts_make_item(list[i]);
        if(!ob) {
            /* The file no longer loads: keep the record rather than lose it. */
            rifts_hold_record(list[i]);
            continue;
        }
        if(ob->move(dest)) {
            /* Does not fit (character or container): held, never dropped.
               The whole record, contents included, is kept. */
            ob->remove();
            if(ob) destruct(ob);
            rifts_hold_record(list[i]);
            continue;
        }
        if(depth == 0 && (list[i][1] || list[i][2])) equip += ({ ob });
        if(pointerp(list[i][4]) && sizeof(list[i][4]))
            rifts_unpack_items(list[i][4], ob, depth + 1);
    }
    return equip;
}

int query_held_count() { return pointerp(__HeldItems) ? sizeof(__HeldItems) : 0; }

/* Give back held items that fit now. Only /cmds/mortal/_collect, for the
   character typing it. A record leaves the held list only after its object
   is in the character's inventory (exactly once). Returns
   ({ shorts collected, shorts still held }). */
mixed *collect_held_items() {
    mixed *keep, *list;
    string *got, *left;
    object ob;
    int i;

    if(this_player() != this_object() || !previous_object() ||
       base_name(previous_object()) != "/cmds/mortal/_collect")
        return ({ ({}), ({}) });
    keep = ({}); got = ({}); left = ({});
    list = pointerp(__HeldItems) ? __HeldItems : ({});
    /* Contents that do not fit their container while unpacking are held
       again by rifts_unpack_items(), into the emptied list. */
    __HeldItems = ({});
    __UnpackCount = 0;
    for(i = 0; i < sizeof(list); i++) {
        if(!pointerp(list[i]) || sizeof(list[i]) < 5 || !stringp(list[i][0])) {
            keep += ({ list[i] });
            continue;
        }
        if(__UnpackCount >= RIFTS_SAVE_MAX_ITEMS) {
            keep += ({ list[i] });
            left += ({ list[i][0] + " (next time)" });
            continue;
        }
        __UnpackCount++;
        ob = rifts_make_item(list[i]);
        if(!ob) {
            keep += ({ list[i] });
            left += ({ list[i][0] + " (cannot be loaded)" });
            continue;
        }
        if(ob->move(this_object())) {
            left += ({ (string)ob->query_short() });
            ob->remove();
            if(ob) destruct(ob);
            keep += ({ list[i] });
            continue;
        }
        if(pointerp(list[i][4]) && sizeof(list[i][4]))
            rifts_unpack_items(list[i][4], ob, 1);
        got += ({ (string)ob->query_short() });
    }
    __HeldItems = keep + __HeldItems;
    if(sizeof(got)) save_player(query_name());
    return ({ got, left });
}

/* Try each limb option of a multi-limb item (e.g. a ring) until it fits. */
static void rifts_wear_on_any_limb(object ob, string id) {
    mixed *limbs;
    int i, j;

    limbs = (mixed *)ob->query_limbs();
    if(!pointerp(limbs)) return;
    for(i = 0; i < sizeof(limbs) && !ob->query_worn(); i++) {
        if(!pointerp(limbs[i])) continue;
        for(j = 0; j < sizeof(limbs[i]) && !ob->query_worn(); j++)
            catch(this_object()->force_me("wear " + id + " on " + limbs[i][j]));
    }
}

/* Re-wear armour and re-wield weapons that were equipped at logout. */
void rifts_reequip(object *equip) {
    int i;
    string *ids;
    string tag;

    if(!equip) return;
    for(i = 0; i < sizeof(equip); i++) {
        if(!equip[i] || environment(equip[i]) != this_object()) continue;
        ids = (string *)equip[i]->query_id();
        if(!ids || !sizeof(ids)) continue;
        if((int)equip[i]->is_armour() && !equip[i]->query_worn()) {
            /* A temporary unique id makes "wear" pick THIS object even
               when identical items are carried (e.g. a ruined and a
               spare jacket). */
            tag = "rifts_reequip_" + i;
            equip[i]->set_id(ids + ({ tag }));
            catch(this_object()->force_me("wear " + tag));
            /* Items with a limb choice (rings) need "wear X on <limb>". */
            if(!equip[i]->query_worn())
                rifts_wear_on_any_limb(equip[i], tag);
            equip[i]->set_id(ids);
        }
        else if((int)equip[i]->is_weapon() && !equip[i]->query_wielded())
            catch(this_object()->force_me("wield " + ids[0]));
    }
}
 
void setup() { 
    object ob;
    object *equip;
    mixed *kept;
    int i;

    master()->create_save();
    call_out("save_player", 2, query_name());
    convert_auto();
    __UnpackCount = 0;
    if(pointerp(__KeptItems) && sizeof(__KeptItems)) {
        kept = __KeptItems;
        __KeptItems = ({});
        equip = rifts_unpack_items(kept, this_object(), 0);
        if(sizeof(equip)) call_out("rifts_reequip", 2, equip);
    }
    if(pointerp(__DeepItems) && sizeof(__DeepItems)) {
        kept = __DeepItems;
        __DeepItems = ({});
        for(i = 0; i < sizeof(kept); i++)
            if(pointerp(kept[i])) rifts_hold_record(kept[i]);
        message("system", sizeof(kept) + " item(s) were packed more than " +
            RIFTS_SAVE_LEVELS + " containers deep. They are held for you, "
            "not lost: type 'collect'.\n", this_object());
    }
    if(!(i = sizeof(__AutoLoad))) return; 
    while(i--) { 
        if(sizeof(__AutoLoad[i]) != 2) continue; 
        if(!stringp(__AutoLoad[i][0]) || !pointerp(__AutoLoad[i][1])) continue; 
        catch(ob = new(__AutoLoad[i][0])); 
        if(!ob) continue; 
        ob->move(this_object()); 
        catch(ob->init_arg(__AutoLoad[i][1]));     
    } 
} 
 
void heart_beat() { 
    int x; 
 
    if((x=time()) - __LastSave < AUTOSAVE_TIME) return; 
    __LastSave = x;
    save_player(query_name()); 
    if(!creatorp(this_object())) message("system", "Autosave.", this_object());
} 
 
nomask void save_player(string nom) { 
    string file, dir;

    if(!nom || nom != query_name()) return;
    pre_save(); 
    file = sprintf("%s/%s/%s", DIR_USERS, nom[0..0], nom+__SAVE_EXTENSION__);
    //debug_message("file: "+file);
    if(file_size(dir = sprintf("%s/%s", DIR_USERS, nom[0..0])) != -2){
    //debug_message("directory "+dir+"  does not exist.");
    }
    unguarded((: save_object, file, 1 :));
} 
 
void pre_save() { 
    object *inv; 
    mixed *tmp; 
    int i; 
    string *keys;
    int j;
 
    __RiftsSavedProps = ([]);
    keys = RIFTS_SAVED_PROPS;
    for(j = 0; j < sizeof(keys); j++)
        if(!undefinedp(this_object()->query_property(keys[j])))
            __RiftsSavedProps[keys[j]] = this_object()->query_property(keys[j]);
    i = sizeof(inv = all_inventory(this_object())); 
    __ItemsValue = 0; 
    __AutoLoad = ({}); 
    __KeptItems = rifts_pack_all(inv);
    __DeepItems = __PackDeep;
    if(__PackSkipped) {
        message("system", "Warning: you carry more than " + RIFTS_SAVE_MAX_ITEMS +
            " items. " + __PackSkipped + " of them will not be saved; drop or "
            "store some.\n", this_object());
        catch(log_file("autosave_limit", sprintf("%s %s: %d items over the save "
            "limit\n", ctime(time()), query_name() || "?", __PackSkipped)));
    }
    while(i--) { 
        if(pointerp(tmp = (mixed *)inv[i]->query_auto_load())) { 
            if(sizeof(tmp) == 2 && pointerp(tmp[1])) 
              __AutoLoad += ({ tmp }); 
        } 
        else __ItemsValue += (int)inv[i]->query_value(); 
    } 
} 
 
nomask int restore_player(string nom) { 
    string file;
    int ok;
    int j;
    string *keys;

    if(previous_object(0) != master()) return 0;
    file = sprintf("%s/%s/%s", DIR_USERS, nom[0..0], nom+__SAVE_EXTENSION__); 
    //debug_message("autosave: file is "+file);
    //debug_message("autosave: I am "+identify(this_object()));
    ok = unguarded((: restore_object, file :));
    if(ok && mapp(__RiftsSavedProps)) {
        keys = RIFTS_SAVED_PROPS;
        for(j = 0; j < sizeof(keys); j++)
            if(!undefinedp(__RiftsSavedProps[keys[j]]))
                this_object()->set_property(keys[j], __RiftsSavedProps[keys[j]]);
    }
    return ok;
} 
 
/* At logout, destroy exactly the objects that were saved (the same pass as
   pre_save: in place or as deep records, within the item budget). Without
   this, a kept container's remove() (std/clean_up.c) moves its contents into
   the player, and they fall into the room when the player object is
   destroyed, while the same items are also saved: one copy saved, one on the
   floor at every logout (release-20261121). Objects that are not saved (not
   kept, or past the item budget, which is warned and logged) keep the old
   behavior. Nested objects go first, deepest first (reverse pre-order). */
int remove() { 
    object *inv, *saved; 
    int i; 
 
    inv = all_inventory(this_object());
    rifts_pack_all(inv);
    saved = __PackObs;
    for(i = sizeof(saved) - 1; i >= 0; i--) {
        if(!saved[i] || environment(saved[i]) == this_object()) continue;
        catch(saved[i]->set_not_equipped());
        if(saved[i]) destruct(saved[i]);
    }
    i = sizeof(inv); 
    while(i--) {
        if(!inv[i]) continue;
        /* autoload items and kept items were saved with the player; destroy
           them here instead of letting them fall to the floor */
        if((mixed *)inv[i]->query_auto_load() || member_array(inv[i], saved) != -1) {
            /* clear worn/wielded state silently so logging out does not
               spam unwear/unwield messages (with real names) to the room */
            catch(inv[i]->set_not_equipped());
            inv[i]->remove();
        }
    }
} 
 
string query_name() { return 0; } 

private mixed *auto_load;
static void convert_auto() {
    if(!auto_load) return;
    __AutoLoad = copy(auto_load);
    auto_load = 0;
}
