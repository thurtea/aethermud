/* /cmds/mortal/_reload.c
   Move charge from a carried e-clip into a ranged weapon.
   Syntax: reload <weapon>
           reload <weapon> with <clip>

   eclip-20261121: the weapon holds its own charge (current_ammo, up to its
   ammo_max). Reload fills only the weapon's free space; what the weapon
   cannot hold stays in the clip, and the clip stays with the player, even
   when empty (it can be recharged). Loaded charge is never overwritten.
   The clip's ammo type must match the weapon's. */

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

int cmd_reload(string str) {
    string wname, cname;
    object weapon, clip;
    object *inv;
    int i, moved, space, wrong;

    if(!str || !strlen(str)) {
        write("Syntax: reload <weapon>\n"
              "        reload <weapon> with <clip>\n");
        return 1;
    }
    if(sscanf(str, "%s with %s", wname, cname) != 2) {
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
    space = (int)ECLIP_D->query_weapon_capacity(weapon) - (int)ECLIP_D->query_loaded(weapon);
    if(space <= 0) {
        write((string)weapon->query_short() + " is already fully charged.\n");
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
        if((int)ECLIP_D->query_charge(clip) <= 0) {
            write((string)clip->query_short() + " is empty.\n");
            return 1;
        }
    } else {
        clip = 0;
        wrong = 0;
        inv = all_inventory(this_player());
        for(i = 0; i < sizeof(inv) && !clip; i++) {
            if(!(int)ECLIP_D->is_clip(inv[i])) continue;
            if(!(int)ECLIP_D->compatible(weapon, inv[i])) { wrong++; continue; }
            if((int)ECLIP_D->query_charge(inv[i]) > 0) clip = inv[i];
        }
        if(!clip) {
            write(wrong ? "None of your e-clips fit " + (string)weapon->query_short() + ".\n"
                        : "You have no charged e-clips that fit " + (string)weapon->query_short() + ".\n");
            return 1;
        }
    }

    moved = (int)ECLIP_D->load_from(weapon, clip);
    write("You reload " + (string)weapon->query_short() + " from " +
        (string)clip->query_short() + ". (" + moved + " shots added, " +
        (int)ECLIP_D->query_loaded(weapon) + "/" +
        (int)ECLIP_D->query_weapon_capacity(weapon) + " loaded)\n");
    say(this_player()->query_cap_name() + " reloads " +
        (string)weapon->query_short() + ".");
    return 1;
}

void help() {
    message("help",
        "Syntax: reload <weapon>\n"
        "        reload <weapon> with <clip>\n\n"
        "Moves charge from an e-clip you carry into a ranged weapon. The weapon\n"
        "takes only what it has room for; the rest stays in the clip, and the\n"
        "clip stays with you even when empty, so it can be recharged. The clip\n"
        "must be the weapon's ammunition type. A clip's short shows its charge,\n"
        "for example 'a standard e-clip (12/30)'.\n\n"
        "Example: reload laser pistol\n"
        "         reload rifle with long e-clip\n\n"
        "See also: unload, shoot, fire, inventory",
        this_player());
}
