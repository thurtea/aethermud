/* /daemon/shop_d.c
 * Player-owned shop stalls. One saved mapping, shop id -> record.
 * Credits only. Stock is stored as base file path + quantity, never as
 * live objects. Every state change is checked, saved and logged.
 * Design: /home/thurtea/servers/aethermud/shop-daemon-design.md
 */

#include <std.h>
#include <save.h>
#include <move.h>
#include <daemons.h>

inherit DAEMON;

#define MAX_PRICE   1000000
#define MAX_ENTRIES 20
#define MAX_QTY     99

mapping __Shops;

int is_staff(object ob);
int is_shop_staff(object ob);
void ensure_stall(string id);
void ensure_all();
int can_manage(string id, object actor);
void shop_log(string id, string who, string action, string detail);
static int save_shops();
static int commit(string id, mapping snap);
static string clean_id(string id);
static int stockable(object ob, object actor);
string find_key(string id, string str);

void create() {
    daemon::create();
    set_no_clean(1);
    __Shops = ([]);
    if(file_exists(SAVE_SHOPS + __SAVE_EXTENSION__)) restore_object(SAVE_SHOPS);
    if(!mapp(__Shops)) __Shops = ([]);
    call_out("ensure_all", 10);
}

/* Make sure each shop's room is loaded, kept loaded, and holds its stall. */
void ensure_stall(string id) {
    object room, st;

    if(!__Shops[id]) return;
    if(catch(__Shops[id]["room"]->set_no_clean(1))) {
        shop_log(id, "daemon", "error", "room failed to load " + __Shops[id]["room"]);
        return;
    }
    room = find_object(__Shops[id]["room"]);
    if(!room) return;
    st = present("shop stall", room);
    if(!st) {
        st = new("/domains/Praxis/obj/shop_stall");
        if(!st) return;
        st->set_shop_id(id);
        st->move(room);
    }
}

void ensure_all() {
    string *ids;
    int i;

    ids = keys(__Shops);
    for(i = 0; i < sizeof(ids); i++) ensure_stall(ids[i]);
}

static int save_shops() {
    return catch(unguarded((: save_object, SAVE_SHOPS :))) ? 0 : 1;
}

/* Save; on failure restore the snapshot taken before the change. */
static int commit(string id, mapping snap) {
    if(save_shops()) return 1;
    if(snap) __Shops[id] = snap;
    return 0;
}

static string clean_id(string id) {
    if(!id || !stringp(id)) return "";
    return lower_case(id);
}

/* Admins only: may manage ANY stall, including its money. */
int is_staff(object ob) {
    if(!ob) return 0;
    return admin_wizp(ob) ? 1 : 0;
}

/* Admins and domain wizards: may create stalls and assign owners. */
int is_shop_staff(object ob) {
    if(!ob) return 0;
    return (admin_wizp(ob) || domain_wizp(ob)) ? 1 : 0;
}

int can_manage(string id, object actor) {
    if(!actor || !__Shops[id]) return 0;
    if(is_staff(actor)) return 1;
    if(__Shops[id]["owner"] == "") return 0;
    return lower_case((string)actor->query_name()) == __Shops[id]["owner"];
}

void shop_log(string id, string who, string action, string detail) {
    int bal;

    bal = __Shops[id] ? __Shops[id]["balance"] : 0;
    log_file("shop_" + id, sprintf("%s %s %s %s bal=%d\n",
      ctime(time()), who, action, detail, bal));
}

/* ---- queries ---- */

string *query_shop_ids() {
    return keys(__Shops);
}

mapping query_shop(string id) {
    id = clean_id(id);
    if(!__Shops[id]) return 0;
    return copy(__Shops[id]);
}

int query_can_manage(string id, object actor) {
    return can_manage(clean_id(id), actor);
}

/* Returns the stock key for str: exact match, else a unique prefix, else
 * a unique substring.
 * Returns "" if none, "?" if ambiguous. */
string find_key(string id, string str) {
    string *ks, *hits;
    int i;

    if(!__Shops[id] || !str || str == "") return "";
    str = lower_case(str);
    if(__Shops[id]["stock"][str]) return str;
    ks = keys(__Shops[id]["stock"]);
    hits = ({});
    for(i = 0; i < sizeof(ks); i++) {
        if(strlen(ks[i]) >= strlen(str) && ks[i][0..strlen(str)-1] == str)
          hits += ({ ks[i] });
    }
    if(sizeof(hits) == 1) return hits[0];
    if(sizeof(hits) > 1) return "?";
    for(i = 0; i < sizeof(ks); i++) {
        if(strsrch(ks[i], str) != -1) hits += ({ ks[i] });
    }
    if(sizeof(hits) == 1) return hits[0];
    if(sizeof(hits) > 1) return "?";
    return "";
}

string query_key(string id, string str) {
    return find_key(clean_id(id), str);
}

/* ---- staff functions ---- */

string create_shop(string id, string room, string name, string desc, object actor) {
    id = clean_id(id);
    if(!actor || actor != this_player() || !is_shop_staff(actor)) return "Permission denied.";
    if(id == "" || strlen(id) > 24) return "Bad shop id.";
    if(__Shops[id]) return "That shop id already exists.";
    if(!room || room == "" || room[0] != '/') return "Bad room path.";
    __Shops[id] = ([ "id": id, "name": name, "desc": desc, "owner": "",
      "room": room, "open": 0, "balance": 0, "stock": ([]),
      "created": time() ]);
    if(!save_shops()) {
        map_delete(__Shops, id);
        return "Could not save the shop. Nothing changed.";
    }
    shop_log(id, (string)actor->query_name(), "create", room);
    ensure_stall(id);
    return "";
}

string assign_owner(string id, string who, object actor) {
    string old;

    id = clean_id(id);
    if(!actor || actor != this_player() || !is_shop_staff(actor)) return "Permission denied.";
    if(!__Shops[id]) return "No such shop.";
    who = (who && who != "none") ? lower_case(who) : "";
    old = __Shops[id]["owner"];
    __Shops[id]["owner"] = who;
    if(!commit(id, 0)) {
        __Shops[id]["owner"] = old;
        return "Could not save. Nothing changed.";
    }
    shop_log(id, (string)actor->query_name(), "assign", old + " -> " + who);
    return "";
}

/* ---- owner functions ---- */

string set_open(string id, int flag, object actor) {
    mapping snap;

    id = clean_id(id);
    if(!actor || actor != this_player()) return "Permission denied.";
    if(!can_manage(id, actor)) {
        if(__Shops[id]) shop_log(id, (string)actor->query_name(), "reject", "open/close");
        return "Only the owner may do that.";
    }
    snap = copy(__Shops[id]);
    __Shops[id]["open"] = flag ? 1 : 0;
    if(!commit(id, snap)) return "Could not save. Nothing changed.";
    shop_log(id, (string)actor->query_name(), flag ? "open" : "close", "");
    return "";
}

static int stockable(object ob, object actor) {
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
    /* Stock is rebuilt from the file, so only items identical to a fresh
       one may be stocked: no damaged or ruined armor, and no object whose
       saved state (e.g. a drained talisman) differs from new. */
    if(!(int)RIFTS_COMBAT_D->armor_is_pristine(ob)) return 0;
    fresh = new(base);
    if(!fresh) return 0;
    ok = ((string)fresh->query_short() == (string)ob->query_short() &&
          (int)fresh->query_mass() == (int)ob->query_mass() &&
          (int)fresh->query_value() == (int)ob->query_value());
    if(ok && function_exists("query_save_state", ob))
        ok = (sprintf("%O", ob->query_save_state()) ==
              sprintf("%O", fresh->query_save_state()));
    destruct(fresh);
    return ok;
}

/* Stocks ONE unit of ob. Repeat to add more. Sets the unit price. */
string stock_item(string id, object ob, int price, object actor) {
    string key, base, nm;
    mapping st, snap;

    id = clean_id(id);
    if(!actor || actor != this_player()) return "Permission denied.";
    if(!can_manage(id, actor)) {
        if(__Shops[id]) shop_log(id, (string)actor->query_name(), "reject", "stock");
        return "Only the owner may do that.";
    }
    if(price < 1 || price > MAX_PRICE) return "Price must be 1 to " + MAX_PRICE + ".";
    if(ob && !(int)RIFTS_COMBAT_D->armor_is_pristine(ob))
        return "Damaged or ruined armor cannot be stocked. Repair it first.";
    if(!stockable(ob, actor)) return "That item cannot be stocked.";
    base = base_name(ob);
    nm = (string)ob->query_name();
    if(!nm || nm == "") return "That item cannot be stocked.";
    key = lower_case(nm);
    snap = copy(__Shops[id]);
    st = __Shops[id]["stock"];
    if(st[key] && st[key]["file"] != base)
      return "You already stock a different item called " + key + ".";
    if(!st[key] && sizeof(st) >= MAX_ENTRIES) return "The stall is full.";
    if(st[key] && st[key]["qty"] >= MAX_QTY) return "No room for more of those.";
    if(!st[key]) st[key] = ([ "file": base, "name": (string)ob->query_short(),
                              "qty": 0, "price": price ]);
    st[key]["qty"] += 1;
    st[key]["price"] = price;
    if(!commit(id, snap)) return "Could not save. Nothing changed.";
    ob->remove();
    if(ob) destruct(ob);
    shop_log(id, (string)actor->query_name(), "stock",
      key + " qty=" + st[key]["qty"] + " price=" + price);
    return "";
}

string unstock_item(string id, string key, int qty, object actor) {
    object *obs;
    mapping e, snap;
    int i;

    id = clean_id(id);
    if(!actor || actor != this_player()) return "Permission denied.";
    if(!can_manage(id, actor)) {
        if(__Shops[id]) shop_log(id, (string)actor->query_name(), "reject", "unstock");
        return "Only the owner may do that.";
    }
    key = find_key(id, key);
    if(key == "?") return "That name is ambiguous.";
    if(key == "") return "The stall has no such item.";
    e = __Shops[id]["stock"][key];
    if(qty < 1 || qty > e["qty"]) return "Bad quantity.";
    obs = ({});
    for(i = 0; i < qty; i++) {
        obs += ({ new(e["file"]) });
        if(!obs[i]) break;
    }
    if(sizeof(obs) != qty || member_array(0, obs) != -1) {
        for(i = 0; i < sizeof(obs); i++) if(obs[i]) destruct(obs[i]);
        return "The item cannot be produced right now.";
    }
    for(i = 0; i < qty; i++) {
        if((int)obs[i]->move(actor) != MOVE_OK) {
            for(i = 0; i < qty; i++) if(obs[i]) destruct(obs[i]);
            return "You cannot carry that much.";
        }
    }
    snap = copy(__Shops[id]);
    e["qty"] -= qty;
    if(e["qty"] < 1) map_delete(__Shops[id]["stock"], key);
    if(!commit(id, snap)) {
        for(i = 0; i < qty; i++) if(obs[i]) destruct(obs[i]);
        return "Could not save. Nothing changed.";
    }
    shop_log(id, (string)actor->query_name(), "unstock", key + " x" + qty);
    return "";
}

string set_price(string id, string key, int price, object actor) {
    mapping snap;

    id = clean_id(id);
    if(!actor || actor != this_player()) return "Permission denied.";
    if(!can_manage(id, actor)) {
        if(__Shops[id]) shop_log(id, (string)actor->query_name(), "reject", "price");
        return "Only the owner may do that.";
    }
    if(price < 1 || price > MAX_PRICE) return "Price must be 1 to " + MAX_PRICE + ".";
    key = find_key(id, key);
    if(key == "?") return "That name is ambiguous.";
    if(key == "") return "The stall has no such item.";
    snap = copy(__Shops[id]);
    __Shops[id]["stock"][key]["price"] = price;
    if(!commit(id, snap)) return "Could not save. Nothing changed.";
    shop_log(id, (string)actor->query_name(), "price", key + " = " + price);
    return "";
}

string deposit(string id, int amt, object actor) {
    mapping snap;

    id = clean_id(id);
    if(!actor || actor != this_player()) return "Permission denied.";
    if(!can_manage(id, actor)) {
        if(__Shops[id]) shop_log(id, (string)actor->query_name(), "reject", "deposit");
        return "Only the owner may do that.";
    }
    if(amt < 1 || amt > MAX_PRICE) return "Bad amount.";
    if((int)actor->query_money("credits") < amt) return "You do not have that many credits.";
    snap = copy(__Shops[id]);
    __Shops[id]["balance"] += amt;
    if(!commit(id, snap)) return "Could not save. Nothing changed.";
    actor->add_money("credits", -amt);
    shop_log(id, (string)actor->query_name(), "deposit", "" + amt);
    return "";
}

string withdraw(string id, int amt, object actor) {
    mapping snap;

    id = clean_id(id);
    if(!actor || actor != this_player()) return "Permission denied.";
    if(!can_manage(id, actor)) {
        if(__Shops[id]) shop_log(id, (string)actor->query_name(), "reject", "withdraw");
        return "Only the owner may do that.";
    }
    if(amt < 1 || amt > __Shops[id]["balance"]) return "The stall does not hold that much.";
    snap = copy(__Shops[id]);
    __Shops[id]["balance"] -= amt;
    if(!commit(id, snap)) return "Could not save. Nothing changed.";
    actor->add_money("credits", amt);
    shop_log(id, (string)actor->query_name(), "withdraw", "" + amt);
    return "";
}

/* Last 15 log lines, owner or staff only. */
string query_log(string id, object actor) {
    string txt, *lines;
    int n;

    id = clean_id(id);
    if(!actor || actor != this_player()) return "Permission denied.";
    if(!can_manage(id, actor)) return "Only the owner may do that.";
    txt = read_file("/log/shop_" + id);
    if(!txt || txt == "") return "The log is empty.";
    lines = explode(txt, "\n") - ({ "" });
    n = sizeof(lines);
    if(n > 15) lines = lines[n-15..n-1];
    return implode(lines, "\n");
}

/* ---- purchase ---- */

string buy(string id, string key, int qty, object buyer) {
    mapping e, snap;
    object *obs;
    int total, i;

    id = clean_id(id);
    if(!buyer || buyer != this_player()) return "Permission denied.";
    if(!__Shops[id]) return "This stall is not in business.";
    if(!__Shops[id]["open"]) return "The stall is closed.";
    if(__Shops[id]["owner"] != "" &&
       lower_case((string)buyer->query_name()) == __Shops[id]["owner"])
      return "You cannot buy from your own stall.";
    key = find_key(id, key);
    if(key == "?") return "Be more specific, that matches several items.";
    if(key == "") return "The stall does not carry that.";
    e = __Shops[id]["stock"][key];
    if(qty < 1) return "Bad quantity.";
    if(qty > e["qty"]) return "The stall only has " + e["qty"] + " of those.";
    total = e["price"] * qty;
    if(total < 1 || total > MAX_PRICE) return "That purchase is too large.";
    if((int)buyer->query_money("credits") < total)
      return "That costs " + total + " credits. You do not have enough.";
    obs = ({});
    for(i = 0; i < qty; i++) {
        obs += ({ new(e["file"]) });
        if(!obs[i]) break;
    }
    if(sizeof(obs) != qty || member_array(0, obs) != -1) {
        for(i = 0; i < sizeof(obs); i++) if(obs[i]) destruct(obs[i]);
        return "The stall cannot produce that right now.";
    }
    for(i = 0; i < qty; i++) {
        if((int)obs[i]->move(buyer) != MOVE_OK) {
            for(i = 0; i < qty; i++) if(obs[i]) destruct(obs[i]);
            return "You cannot carry that. You have not been charged.";
        }
    }
    snap = copy(__Shops[id]);
    __Shops[id]["balance"] += total;
    e["qty"] -= qty;
    if(e["qty"] < 1) map_delete(__Shops[id]["stock"], key);
    if(!commit(id, snap)) {
        for(i = 0; i < qty; i++) if(obs[i]) destruct(obs[i]);
        return "Could not save. You have not been charged.";
    }
    buyer->add_money("credits", -total);
    shop_log(id, (string)buyer->query_name(), "buy",
      key + " x" + qty + " for " + total);
    return "";
}
