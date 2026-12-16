/* /cmds/mortal/_unload.c
   Move a ranged weapon's charge back into e-clips you carry.
   Syntax: unload <weapon>
           unload <weapon> into <clip>

   eclip-20261121: the weapon holds its own charge; no clip is inside it.
   Unload never creates a clip. It fills compatible clips you carry (the
   named one, or partly charged ones first, then empty ones), and whatever
   does not fit stays in the weapon. Charge is moved, never lost or added. */

#include <std.h>

inherit DAEMON;

#define ECLIP_D "/daemon/eclip_d"

object find_carried(string what, int want_weapon) {
    object ob;
    object *inv;
    int i;

    ob = present(what, this_player());
    if(ob && (want_weapon ? (int)ob->query_property("ranged") : (int)ECLIP_D->is_clip(ob)))
        return ob;
    inv = all_inventory(this_player());
    for(i = 0; i < sizeof(inv); i++) {
        if(!inv[i]->query_short()) continue;
        if(strsrch(lower_case((string)inv[i]->query_short()), what) == -1) continue;
        if(want_weapon ? (int)inv[i]->query_property("ranged") : (int)ECLIP_D->is_clip(inv[i]))
            return inv[i];
    }
    return 0;
}

int cmd_unload(string str) {
    string wname, cname;
    object weapon, clip;
    object *inv, *order;
    int i, moved, total;

    if(!str || !strlen(str)) {
        write("Syntax: unload <weapon>\n"
              "        unload <weapon> into <clip>\n");
        return 1;
    }
    if(sscanf(str, "%s into %s", wname, cname) != 2) {
        wname = str;
        cname = "";
    }
    wname = lower_case(wname);
    cname = lower_case(cname);

    weapon = find_carried(wname, 1);
    if(!weapon) {
        write("You are not carrying a ranged weapon matching '" + wname + "'.\n");
        return 1;
    }
    if(!(int)ECLIP_D->uses_clips(weapon)) {
        write((string)weapon->query_short() + " does not take e-clips.\n");
        return 1;
    }
    if((int)ECLIP_D->query_loaded(weapon) <= 0) {
        write((string)weapon->query_short() + " is already empty.\n");
        return 1;
    }

    if(sizeof(cname)) {
        clip = find_carried(cname, 0);
        if(!clip) {
            write("You are not carrying an e-clip matching '" + cname + "'.\n");
            return 1;
        }
        if(!(int)ECLIP_D->compatible(weapon, clip)) {
            write((string)clip->query_short() + " does not fit " +
                (string)weapon->query_short() + ".\n");
            return 1;
        }
        order = ({ clip });
    } else {
        /* partly charged clips first, then empty ones */
        order = ({});
        inv = all_inventory(this_player());
        for(i = 0; i < sizeof(inv); i++)
            if((int)ECLIP_D->compatible(weapon, inv[i]) && (int)ECLIP_D->query_charge(inv[i]) > 0)
                order += ({ inv[i] });
        for(i = 0; i < sizeof(inv); i++)
            if((int)ECLIP_D->compatible(weapon, inv[i]) && (int)ECLIP_D->query_charge(inv[i]) <= 0)
                order += ({ inv[i] });
    }

    total = 0;
    for(i = 0; i < sizeof(order) && (int)ECLIP_D->query_loaded(weapon) > 0; i++) {
        moved = (int)ECLIP_D->unload_into(weapon, order[i]);
        if(moved > 0) {
            total += moved;
            write("You move " + moved + " shots into " + (string)order[i]->query_short() + ".\n");
        }
    }
    if(!total) {
        write("You have no e-clip with room for the charge. It stays in " +
            (string)weapon->query_short() + ".\n");
        return 1;
    }
    if((int)ECLIP_D->query_loaded(weapon) > 0)
        write((int)ECLIP_D->query_loaded(weapon) + " shots did not fit and stay in " +
            (string)weapon->query_short() + ".\n");
    say(this_player()->query_cap_name() + " unloads " +
        (string)weapon->query_short() + ".");
    return 1;
}

void help() {
    message("help",
        "Syntax: unload <weapon>\n"
        "        unload <weapon> into <clip>\n\n"
        "Moves a ranged weapon's charge back into e-clips you carry, partly\n"
        "charged clips first. Nothing is created: you need a clip of the\n"
        "weapon's type with room. Charge that does not fit stays in the weapon.\n\n"
        "See also: reload, shoot, inventory",
        this_player());
}
