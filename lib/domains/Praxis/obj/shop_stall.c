/* /domains/Praxis/obj/shop_stall.c
 * A player-run vendor stall. Bound to a shop id in /daemon/shop_d.
 * Buyers use 'list' and 'buy'. Owners use the 'stall' command.
 */

#include <std.h>
#include <daemons.h>

inherit OBJECT;

string __ShopId;

void create() {
    ::create();
    __ShopId = "";
    set_name("stall");
    set_id( ({ "stall", "shop stall", "vendor stall", "counter" }) );
    set_short("a vendor stall");
    set_long(
      "A salvaged-metal stall with a hinged awning and a hand-lettered "
      "price board. Type 'list' to see what is for sale, and 'buy <item>' "
      "to purchase.");
    set_mass(5000);
    set_prevent_get("The stall is bolted to the ground.");
}

void set_shop_id(string id) {
    __ShopId = id;
}

string query_shop_id() {
    return __ShopId;
}

void init() {
    ::init();
    add_action("do_list", "list");
    add_action("do_buy", "buy");
}

int do_list(string str) {
    mapping s, st;
    string *ks;
    string out;
    int i;

    s = (mapping)SHOP_D->query_shop(__ShopId);
    if(!s) {
        write("This stall is not in business.\n");
        return 1;
    }
    if(!s["open"] && !(int)SHOP_D->query_can_manage(__ShopId, this_player())) {
        write("The stall is closed.\n");
        return 1;
    }
    st = s["stock"];
    out = s["name"] + (s["open"] ? "" : " (closed)") + "\n";
    if(s["desc"] && s["desc"] != "") out += s["desc"] + "\n";
    if(!sizeof(st)) {
        write(out + "Nothing is for sale right now.\n");
        return 1;
    }
    out += sprintf(" %-30s %5s %10s\n", "Item", "Qty", "Price");
    out += " ------------------------------ ----- ----------\n";
    ks = sort_array(keys(st), 1);
    for(i = 0; i < sizeof(ks); i++)
      out += sprintf(" %-30s %5d %10d\n", ks[i], st[ks[i]]["qty"],
        st[ks[i]]["price"]);
    write(out + "Prices are in credits. Type 'buy <item>' or 'buy <n> <item>'.\n");
    return 1;
}

int do_buy(string str) {
    string err, name;
    int qty;
    mapping s;

    if(!str || str == "") {
        write("Buy what? Type 'list' to see what is for sale.\n");
        return 1;
    }
    s = (mapping)SHOP_D->query_shop(__ShopId);
    if(!s || s["room"] != base_name(environment(this_object()))) {
        write("This stall is not in business.\n");
        return 1;
    }
    qty = 1;
    name = str;
    if(sscanf(str, "%d %s", qty, name) != 2) {
        qty = 1;
        name = str;
    }
    err = (string)SHOP_D->buy(__ShopId, name, qty, this_player());
    if(err != "") {
        write(err + "\n");
        return 1;
    }
    write("You buy " + (qty > 1 ? qty + " x " : "") + name + ".\n");
    say((string)this_player()->query_cap_name() + " buys something from the stall.\n");
    return 1;
}
