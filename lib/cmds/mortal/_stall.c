/* /cmds/mortal/_stall.c
 * Owner commands for a vendor stall in your current room.
 * stall info | stock <item> <price> | unstock <item> [n] | price <item> <price>
 * stall open | close | deposit <n> | withdraw <n> | log
 */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

int help();
mixed *split_last(string rest);

/* Splits "combat knife 500" into ({ "combat knife", 500 }), or 0. */
mixed *split_last(string rest) {
    string *w;
    int n, k;

    if(!rest || rest == "") return 0;
    w = explode(rest, " ") - ({ "" });
    k = sizeof(w);
    if(k < 2) return 0;
    n = to_int(w[k-1]);
    if(n < 1) return 0;
    return ({ implode(w[0..k-2], " "), n });
}

int cmd_stall(string str) {
    object stall;
    string id, sub, rest, err, item;
    mixed *sp;
    mapping s, st;
    string *ks;
    int n, price, i;

    stall = present("shop stall", environment(this_player()));
    if(!stall || !(id = (string)stall->query_shop_id()) || id == "") {
        notify_fail("There is no vendor stall here.\n");
        return 0;
    }
    if(!str || str == "") return help();
    if(sscanf(str, "%s %s", sub, rest) != 2) {
        sub = str;
        rest = "";
    }
    sub = lower_case(sub);
    err = "";
    if(sub == "info") {
        s = (mapping)SHOP_D->query_shop(id);
        if(!s) { write("This stall is not in business.\n"); return 1; }
        if(!(int)SHOP_D->query_can_manage(id, this_player())) {
            write("Only the owner may do that.\n");
            return 1;
        }
        write("Stall " + id + ": " + (s["open"] ? "open" : "closed") +
          ", balance " + s["balance"] + " credits, owner " +
          (s["owner"] == "" ? "(none)" : capitalize(s["owner"])) + ".\n");
        st = s["stock"];
        ks = sort_array(keys(st), 1);
        for(i = 0; i < sizeof(ks); i++)
          write(sprintf("  %-28s %3d @ %d\n", ks[i], st[ks[i]]["qty"], st[ks[i]]["price"]));
        return 1;
    }
    if(sub == "open" || sub == "close") err = (string)SHOP_D->set_open(id, sub == "open", this_player());
    else if(sub == "log") {
        err = (string)SHOP_D->query_log(id, this_player());
        write(err + "\n");
        return 1;
    }
    else if(sub == "deposit" || sub == "withdraw") {
        n = to_int(rest);
        if(n < 1) { write("Usage: stall " + sub + " <credits>\n"); return 1; }
        if(sub == "deposit") err = (string)SHOP_D->deposit(id, n, this_player());
        else err = (string)SHOP_D->withdraw(id, n, this_player());
    }
    else if(sub == "stock") {
        if(!(sp = split_last(rest))) {
            write("Usage: stall stock <item> <price>   (adds one unit; repeat for more)\n");
            return 1;
        }
        item = sp[0];
        price = sp[1];
        err = (string)SHOP_D->stock_item(id, present(item, this_player()), price, this_player());
    }
    else if(sub == "unstock") {
        n = 1;
        item = rest;
        if((string)SHOP_D->query_key(id, rest) == "" && (sp = split_last(rest))) {
            item = sp[0];
            n = sp[1];
        }
        err = (string)SHOP_D->unstock_item(id, item, n, this_player());
    }
    else if(sub == "price") {
        if(!(sp = split_last(rest))) {
            write("Usage: stall price <item> <price>\n");
            return 1;
        }
        item = sp[0];
        price = sp[1];
        err = (string)SHOP_D->set_price(id, item, price, this_player());
    }
    else return help();
    if(err != "") write(err + "\n");
    else write("Done.\n");
    return 1;
}

int help() {
    write("Owner commands for a vendor stall in this room:\n"
      "  stall info\n  stall stock <item> <price>\n  stall unstock <item> [n]\n"
      "  stall price <item> <price>\n  stall open | close\n"
      "  stall deposit <credits> | withdraw <credits>\n  stall log\n"
      "Buyers use 'list' and 'buy <item>'.\n");
    return 1;
}
