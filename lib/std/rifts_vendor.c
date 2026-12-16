/* /std/rifts_vendor.c
   Credit-based shop mixin for Rifts NPC merchants.
   Item mapping: keyword -> ({ file_path, price, display_name })
   Currency defaults to credits. Stock is cloned on purchase (infinite supply). */

#include <std.h>

inherit "/std/rifts_npc";

private mapping __shop_items;
private int __shop_sells;
private string __shop_currency;

void create() {
    ::create();
    __shop_items = ([]);
    __shop_sells = 1;
    __shop_currency = "credits";
    set_property("rifts_no_flee", 1);
}

void set_shop_items(mapping items) {
    if(!items) items = ([]);
    __shop_items = items;
}

void set_shop_sells(int flag) {
    __shop_sells = flag ? 1 : 0;
}

void set_shop_currency(string curr) {
    if(!curr || !sizeof(curr)) curr = "credits";
    __shop_currency = curr;
}

mapping query_shop_items() {
    return __shop_items;
}

int query_shop_sells() {
    return __shop_sells;
}

string query_shop_currency() {
    return __shop_currency;
}

void init() {
    ::init();
    add_action("shop_list", "list");
    add_action("shop_buy", "buy");
    if(__shop_sells) {
        add_action("shop_sell", "sell");
        add_action("shop_value", "value");
    }
}

/* eclipshop-20261122: an exact key wins; otherwise the longest key found
   inside what was typed ("long clip" is not sold as "clip"); otherwise the
   shortest key that contains what was typed. Mapping order no longer
   decides which item is sold. */
private string find_shop_key(string str) {
    string *ks;
    string s, best;
    int i;

    if(!str || !sizeof(str)) return "";
    if(!__shop_items || !sizeof(__shop_items)) return "";
    s = lower_case(str);
    if(!undefinedp(__shop_items[s])) return s;
    ks = keys(__shop_items);
    best = "";
    for(i = 0; i < sizeof(ks); i++) {
        if(strsrch(s, ks[i]) != -1 && sizeof(ks[i]) > sizeof(best))
            best = ks[i];
    }
    if(sizeof(best)) return best;
    for(i = 0; i < sizeof(ks); i++) {
        if(strsrch(ks[i], s) != -1 && (!sizeof(best) || sizeof(ks[i]) < sizeof(best)))
            best = ks[i];
    }
    return best;
}

/* Other merchants (rifts_vendor NPCs) standing in the same room. */
private object *other_vendors() {
    object env;
    object *inv;
    object *ret;
    int i;

    ret = ({});
    env = environment(this_object());
    if(!env) return ret;
    inv = all_inventory(env);
    for(i = 0; i < sizeof(inv); i++) {
        if(inv[i] != this_object() && living(inv[i]) &&
          function_exists("query_shop_items", inv[i]))
            ret += ({ inv[i] });
    }
    return ret;
}

/* True when str names a different merchant here and not this one. Used so
   "list zera" or "buy hawk from zera" reaches Zera even when another
   vendor in the room registered its list/buy action later. */
private int names_other_vendor(string str) {
    object *v;
    int i;

    if(!str || !sizeof(str)) return 0;
    str = lower_case(str);
    if(id(str)) return 0;
    v = other_vendors();
    for(i = 0; i < sizeof(v); i++)
        if(v[i]->id(str)) return 1;
    return 0;
}

private mixed query_shop_entry(string key) {
    if(!key || !sizeof(key)) return 0;
    return __shop_items[key];
}

private int sell_offer(object ob) {
    int val;
    int offer;

    val = (int)ob->query_value();
    if(val <= 0) return 0;
    offer = val / 2;
    if(offer < 1) offer = 1;
    return offer;
}

int shop_list(string str) {
    string *ks;
    string seen;
    mixed item;
    object *others;
    string *names;
    int i;

    if(names_other_vendor(str)) return 0;
    if(!__shop_items || !sizeof(__shop_items)) {
        say_here("I have nothing for sale right now.");
        return 1;
    }
    seen = "";
    write(query_npc_name() + " says: Here's what I carry:\n");
    write(" Item                             Price\n");
    write(" -------------------------------- ----------\n");
    ks = keys(__shop_items);
    i = sizeof(ks);
    while(i--) {
        item = __shop_items[ks[i]];
        if(!item || !sizeof(item) || sizeof(item) < 3) continue;
        if(strsrch(seen, item[2]) != -1) continue;
        seen += item[2];
        write(sprintf(" %-32s %d %s\n", item[2], item[1], __shop_currency));
    }
    others = other_vendors();
    if(sizeof(others) && (!str || !sizeof(str))) {
        names = ({});
        for(i = 0; i < sizeof(others); i++)
            names += ({ (string)others[i]->query_npc_name() });
        write("Also trading here: " + implode(names, ", ") +
            ". Type 'list <name>' to see their goods.\n");
    }
    return 1;
}

int shop_buy(string str) {
    string key;
    mixed item;
    object ob;
    object buyer;
    object env;
    int price;
    string what;
    string who;
    int named_me;

    if(!str || !sizeof(str)) {
        write("Buy what? Type 'list' to see available goods.\n");
        return 1;
    }
    named_me = 0;
    if(sscanf(str, "%s from %s", what, who) == 2) {
        if(names_other_vendor(who)) return 0;
        if(id(lower_case(who))) named_me = 1;
        str = what;
    }
    key = find_shop_key(str);
    if(!key || !sizeof(key)) {
        /* Let another merchant in the room try before refusing. */
        if(!named_me && sizeof(other_vendors())) {
            notify_fail("Nobody here sells that. Type 'list' to see what is "
                "for sale.\n");
            return 0;
        }
        say_here("I don't carry that. Type 'list' to see what I've got.");
        return 1;
    }
    item = query_shop_entry(key);
    if(!item || sizeof(item) < 3) {
        say_here("That item is not available right now.");
        return 1;
    }
    buyer = this_player();
    price = item[1];
    if((int)buyer->query_money(__shop_currency) < price) {
        say_here("You're a bit short. That costs " + price + " " +
            __shop_currency + ".");
        return 1;
    }
    ob = clone_object(item[0]);
    if(!ob) {
        say_here("I'm out of that right now.");
        return 1;
    }
    buyer->add_money(__shop_currency, -price);
    if(function_exists("set_owner", ob) && living(ob)) {
        /* A pet (std/rifts_pet): settle it beside the buyer and bond it,
           the same way the falconer hands over a hawk. Without an owner
           every pet command ignores the buyer. */
        env = environment(buyer);
        if(!env || ob->move(env)) {
            buyer->add_money(__shop_currency, price);
            destruct(ob);
            say_here("I can't settle that animal with you here.");
            return 1;
        }
        ob->set_owner(buyer);
        write("You pay " + price + " " + __shop_currency + ". " +
            query_npc_name() + " hands over " + item[2] + ". It is yours now.\n");
        tell_room(env,
            query_npc_name() + " hands " + (string)buyer->query_cap_name() +
            " " + item[2] + ".\n",
            ({ this_object(), buyer }));
        return 1;
    }
    if(ob->move(buyer)) {
        buyer->add_money(__shop_currency, price);
        destruct(ob);
        write("You can't carry that.\n");
        return 1;
    }
    write("You pay " + price + " " + __shop_currency + ". " +
        query_npc_name() + " hands you " + item[2] + ".\n");
    env = environment(this_object());
    if(env) {
        tell_room(env,
            query_npc_name() + " hands " + (string)buyer->query_cap_name() +
            " " + item[2] + ".\n",
            ({ this_object(), buyer }));
    }
    return 1;
}

int shop_value(string str) {
    object ob;
    int offer;

    if(!__shop_sells) {
        say_here("I don't buy goods here.");
        return 1;
    }
    if(!str || !sizeof(str)) {
        write("Value what? Name an item you're carrying.\n");
        return 1;
    }
    ob = present(str, this_player());
    if(!ob) {
        say_here("I don't see that on you.");
        return 1;
    }
    offer = sell_offer(ob);
    if(offer <= 0) {
        say_here("I wouldn't give you a credit for that.");
        return 1;
    }
    say_here("I'd give you " + offer + " " + __shop_currency + " for " +
        (string)ob->query_short() + ".");
    return 1;
}

int shop_sell(string str) {
    object ob;
    int offer;

    if(!__shop_sells) {
        say_here("I don't buy goods here.");
        return 1;
    }
    if(!str || !sizeof(str)) {
        write("Sell what? Name an item you're carrying.\n");
        return 1;
    }
    ob = present(str, this_player());
    if(!ob) {
        say_here("I don't see that on you.");
        return 1;
    }
    offer = sell_offer(ob);
    if(offer <= 0) {
        say_here("I wouldn't give you a credit for that.");
        return 1;
    }
    ob->move(this_object());
    this_player()->add_money(__shop_currency, offer);
    write(query_npc_name() + " pays you " + offer + " " + __shop_currency +
        " for " + (string)ob->query_short() + ".\n");
    tell_room(environment(this_object()),
        (string)this_player()->query_cap_name() + " sells " +
        (string)ob->query_short() + " to " + query_npc_name() + ".\n",
        ({ this_object(), this_player() }));
    return 1;
}
