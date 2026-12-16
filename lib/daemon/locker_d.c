/* /daemon/locker_d.c
   lockers-20261126: personal storage lockers (proposed-features.md: housing/storage lockers in Splynn,
   Camelot and possibly elsewhere). The smallest version: one locker per character, shared by every
   locker room. Same safety model as /daemon/shop_d.c: an item is stored as its base file and a quantity,
   never as a live object, and only when it is identical to a fresh one (so nothing is lost by rebuilding
   it); every change is saved first, then items move. No fee (none is set in any source; see
   docs/owner-decisions.md "Needs owner"). */
#include <std.h>
#include <move.h>
#include <daemons.h>

inherit DAEMON;

#define SAVE_LOCKERS "/daemon/save/lockers"
#define MAX_ENTRIES 20
#define MAX_QTY     20

mapping __Lockers;    /* character name : ([ key : ([ "file", "name", "qty" ]) ]) */

static int storable(object ob, object actor);
string store(object ob, object actor);
string retrieve(string what, int qty, object actor);
string *contents(object actor);

void create() {
    daemon::create();
    set_no_clean(1);
    __Lockers = ([]);
    if(file_exists(SAVE_LOCKERS + __SAVE_EXTENSION__)) restore_object(SAVE_LOCKERS);
    if(!mapp(__Lockers)) __Lockers = ([]);
}

static int save_lockers() { return catch(unguarded((: save_object, SAVE_LOCKERS :))) ? 0 : 1; }

private void llog(string who, string what) { log_file("lockers", ctime(time()) + " " + who + " " + what + "\n"); }

/* the shop_d rule: only items identical to a fresh copy, carried, not worn, wielded or holding anything */
static int storable(object ob, object actor) {
    string base;
    object fresh;
    int ok;

    if(!ob || environment(ob) != actor) return 0;
    base = base_name(ob);
    if(strsrch(base, "/equipment/") == -1 || base[0..8] != "/domains/") return 0;
    if(first_inventory(ob)) return 0;
    if(ob->query_auto_load()) return 0;
    if((int)ob->query_property("trade_offered")) return 0;
    if(ob->query_worn() || ob->query_wielded()) return 0;
    if(!ob->get()) return 0;
    if(!(int)RIFTS_COMBAT_D->armor_is_pristine(ob)) return 0;
    fresh = new(base);
    if(!fresh) return 0;
    ok = ((string)fresh->query_short() == (string)ob->query_short() &&
          (int)fresh->query_mass() == (int)ob->query_mass() &&
          (int)fresh->query_value() == (int)ob->query_value());
    if(ok && function_exists("query_save_state", ob))
        ok = (sprintf("%O", ob->query_save_state()) == sprintf("%O", fresh->query_save_state()));
    destruct(fresh);
    return ok;
}

string *contents(object actor) {
    mapping m;
    string *k, *out;
    int i;

    if(!actor || !userp(actor)) return ({});
    m = __Lockers[(string)actor->query_name()];
    if(!m) return ({});
    k = sort_array(keys(m), 1); out = ({});
    for(i = 0; i < sizeof(k); i++) out += ({ sprintf("%-20s x%d", m[k[i]]["name"], m[k[i]]["qty"]) });
    return out;
}

string store(object ob, object actor) {
    string me, key, base;
    mapping m, snap;

    if(!actor || actor != this_player() || !userp(actor)) return "Permission denied.";
    if(!ob) return "Store what?";
    if(!storable(ob, actor)) return "That cannot go in a locker (only unused equipment you carry, not worn or wielded, and nothing inside it).";
    me = (string)actor->query_name(); base = base_name(ob); key = lower_case((string)ob->query_name());
    if(!key || key == "") return "That cannot go in a locker.";
    snap = copy(__Lockers);
    if(!(m = __Lockers[me])) m = __Lockers[me] = ([]);
    if(m[key] && m[key]["file"] != base) return "Your locker already holds a different item called " + key + ".";
    if(!m[key] && sizeof(m) >= MAX_ENTRIES) return "Your locker is full.";
    if(m[key] && m[key]["qty"] >= MAX_QTY) return "No room for more of those.";
    if(!m[key]) m[key] = ([ "file" : base, "name" : (string)ob->query_short(), "qty" : 0 ]);
    m[key]["qty"] += 1;
    if(!save_lockers()) { __Lockers = snap; return "Could not save. Nothing changed."; }
    llog(me, "store " + base);
    ob->remove();
    if(ob) destruct(ob);
    return "";
}

string retrieve(string what, int qty, object actor) {
    string me, key, *k;
    mapping m, e, snap;
    object *obs;
    int i;

    if(!actor || actor != this_player() || !userp(actor)) return "Permission denied.";
    me = (string)actor->query_name();
    if(!(m = __Lockers[me]) || !sizeof(m)) return "Your locker is empty.";
    what = lower_case(what || "");
    key = m[what] ? what : 0;
    if(!key) {
        k = ({});
        for(i = 0; i < sizeof(keys(m)); i++) if(strsrch(keys(m)[i], what) != -1) k += ({ keys(m)[i] });
        if(sizeof(k) == 1) key = k[0]; else if(sizeof(k) > 1) return "Which one? Be more exact.";
    }
    if(!key) return "Your locker holds nothing like that.";
    e = m[key];
    if(qty < 1 || qty > e["qty"]) return "You have " + e["qty"] + " of those in your locker.";
    obs = ({});
    for(i = 0; i < qty; i++) { obs += ({ new(e["file"]) }); if(!obs[i]) break; }
    if(sizeof(obs) != qty || member_array(0, obs) != -1) { for(i = 0; i < sizeof(obs); i++) if(obs[i]) destruct(obs[i]); return "That cannot be taken out right now."; }
    for(i = 0; i < qty; i++)
        if((int)obs[i]->move(actor) != MOVE_OK) { for(i = 0; i < qty; i++) if(obs[i]) destruct(obs[i]); return "You cannot carry that much."; }
    snap = copy(__Lockers);
    e["qty"] -= qty;
    if(e["qty"] < 1) map_delete(m, key);
    if(!sizeof(m)) map_delete(__Lockers, me);
    if(!save_lockers()) { __Lockers = snap; for(i = 0; i < qty; i++) if(obs[i]) destruct(obs[i]); return "Could not save. Nothing changed."; }
    llog(me, "retrieve " + e["file"] + " x" + qty);
    return "";
}
