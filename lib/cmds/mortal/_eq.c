/* /cmds/mortal/_eq.c
   Show worn equipment and wielded weapons in formatted slots.
   Syntax: eq */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

#define EQ_TOP  "+------------------------------------------------------------+"
#define EQ_HDR  "|                         EQUIPMENT                          |"
/* vitals-20261127: every row is 62 columns, the width of EQ_TOP (blank rows
   were 60 and the header 61, so their right border was out of line). */
#define EQ_BLANK "|                                                            |"
#define EQ_SEP  "+------------------------------------------------------------+"

/* Body armor (the layer that absorbs hits) always shows as Armor; any
   other piece is placed by its type, even if it carries rifts_slot
   "armor" (e.g. an MDC helmet shows under Head). */
private string slot_name_from_ob(object ob) {
    string slot, type;

    if((int)RIFTS_COMBAT_D->is_body_armor(ob)) return "Armor";
    slot = (string)ob->query_property("rifts_slot");
    if(slot && sizeof(slot) && lower_case(slot) != "armor")
        return capitalize(slot);
    type = lower_case((string)ob->query_type() || "");
    if(!sizeof(type)) return "Other";
    switch(type) {
    case "helmet":      return "Head";
    case "head armour": return "Head";
    case "visor":       return "Eyes";
    case "goggles":     return "Eyes";
    case "glove":       return "Hands";
    case "gloves":      return "Hands";
    case "boot":        return "Feet";
    case "boots":       return "Feet";
    case "pants":       return "Legs";
    case "shirt":       return "Shirt";
    case "necklace":    return "Neck";
    case "neck":        return "Neck";
    case "ring":        return "Finger";
    case "cloak":       return "Back";
    case "belt":        return "Belt";
    case "backpack":    return "Back";
    case "shield":      return "Shield";
    default:            return capitalize(type);
    }
}

/* Real capacity from the combat daemon; broken armor shows 0 and (broken). */
private string armor_tag(object ob) {
    string u;
    int ar;

    u = (string)RIFTS_COMBAT_D->armor_unit(ob);
    if(u == "mdc" || u == "sdc") {
        return "[" + upper_case(u) + " " +
            (int)RIFTS_COMBAT_D->armor_current(ob) + "/" +
            (int)RIFTS_COMBAT_D->armor_max(ob) + "]" +
            ((int)RIFTS_COMBAT_D->armor_is_broken(ob) ? " (broken)" : "");
    }
    ar = (int)ob->query_property("armor_ar");
    if(ar > 0) return "[AC " + ar + "]";
    return "";
}

private string item_line(object ob) {
    string tag, nm;

    int room;

    nm  = capitalize((string)ob->query_name());
    tag = armor_tag(ob);
    if(!tag || !sizeof(tag)) return nm[0..42];
    /* fit name + tag in the 43-column item field */
    room = 42 - sizeof(tag);
    if(room < 8) room = 8;
    if(sizeof(nm) > room) nm = nm[0..room - 2] + "~";
    return sprintf("%-*s %s", room, nm, tag);
}

private string eq_row(string label, string item_str) {
    return sprintf("| %-14s %-43s |", label, item_str);
}

int cmd_eq(string str) {
    object *inv, ob;
    string *slot_order;
    mapping slot_map;
    object right_wield, left_wield;
    string ws, cur_slot;
    string *ks;
    int i, j;

    slot_order = ({ "Head", "Eyes", "Neck", "Shirt", "Back", "Belt",
                    "Legs", "Hands", "Finger", "Feet", "Shield" });

    inv = all_inventory(this_player());
    slot_map    = ([]);
    right_wield = 0;
    left_wield  = 0;

    for(i = 0; i < sizeof(inv); i++) {
        ob = inv[i];
        if(!ob) continue;
        if((int)ob->is_weapon() &&
           ob->query_wielded() == this_player()) {
            ws = (string)ob->query_short();
            if(ws && strsrch(ws, "right") != -1) {
                right_wield = ob;
            } else if(ws && strsrch(ws, "left") != -1) {
                left_wield = ob;
            } else if(!right_wield) {
                right_wield = ob;
            }
            continue;
        }
        if((int)ob->is_armour() &&
           ob->query_worn() == this_player()) {
            cur_slot = slot_name_from_ob(ob);
            if(!pointerp(slot_map[cur_slot])) slot_map[cur_slot] = ({});
            slot_map[cur_slot] += ({ ob });
        }
    }

    write(EQ_TOP + "\n");
    write(EQ_HDR + "\n");
    write(EQ_SEP + "\n");

    /* Armor slot at top: every worn body armor layer, absorbing layer first
       is decided by the combat daemon (highest capacity). */
    if(pointerp(slot_map["Armor"]) && sizeof(slot_map["Armor"])) {
        for(i = 0; i < sizeof(slot_map["Armor"]); i++)
            write(eq_row(i ? "" : "Armor:", item_line(slot_map["Armor"][i])) + "\n");
    } else {
        write(eq_row("Armor:", "(nothing)") + "\n");
    }
    write(EQ_BLANK + "\n");

    for(j = 0; j < sizeof(slot_order); j++) {
        cur_slot = slot_order[j];
        if(pointerp(slot_map[cur_slot]) && sizeof(slot_map[cur_slot])) {
            for(i = 0; i < sizeof(slot_map[cur_slot]); i++)
                write(eq_row(i ? "" : cur_slot + ":",
                    item_line(slot_map[cur_slot][i])) + "\n");
        } else {
            write(eq_row(cur_slot + ":", "(nothing)") + "\n");
        }
    }
    /* Any slot not in the fixed order (e.g. custom types). */
    ks = keys(slot_map);
    for(j = 0; j < sizeof(ks); j++) {
        if(ks[j] == "Armor" || member_array(ks[j], slot_order) != -1) continue;
        for(i = 0; i < sizeof(slot_map[ks[j]]); i++)
            write(eq_row(i ? "" : ks[j] + ":",
                item_line(slot_map[ks[j]][i])) + "\n");
    }

    write(EQ_BLANK + "\n");
    if(right_wield)
        write(eq_row("Wielded R:", capitalize(
            (string)right_wield->query_name())) + "\n");
    else
        write(eq_row("Wielded R:", "(nothing)") + "\n");

    if(left_wield)
        write(eq_row("Wielded L:", capitalize(
            (string)left_wield->query_name())) + "\n");
    else
        write(eq_row("Wielded L:", "(nothing)") + "\n");

    write(EQ_TOP + "\n");
    return 1;
}

void help() {
    write(
        "Syntax: eq\n\n"
        "Displays worn equipment and wielded weapons by slot.\n\n"
        "See also: worn, inventory, score\n"
    );
}
