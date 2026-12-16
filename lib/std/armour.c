//      /std/armour.c
//      from the Nightmare Mudlib
//      the basic inherited armour object
//      created by Descartes of Borg 25 june 1993
 
#include <std.h>
#include <move.h>
 
inherit OBJECT;
 
private mapping armour_save;
private static mapping armour_static;
 
void unwear();
static string bare_short(string s);
void extinguish_glow();
void unequip();
void set_not_equipped();
void set_ac(int x);
void set_illuminate(int x);
void set_limbs(mixed *borg);
void set_wear(mixed val);
void set_remove(mixed val);
void set_type(string str);
int query_ac();
mixed *query_limbs();
string query_wear_string();
object query_wear_func();
string query_remove_string();
object query_remove_func();
string query_type();
object query_worn();
 
private int armour_fits_wearer(object wearer) {
    string race;
    int dragon_form;
    int armor_dragon;

    if(!wearer) return 1;
    race = lower_case((string)wearer->query_race());
    if(strsrch(race, "great horned dragon") == -1) return 1;

    dragon_form = (int)wearer->query_property("dragon_sized");
    if(!dragon_form && !(int)wearer->query_property("metamorphed"))
        dragon_form = 1;
    armor_dragon = (int)this_object()->query_property("dragon_sized");
    if(dragon_form && !armor_dragon)
        return 0;
    if(!dragon_form && armor_dragon)
        return -1;
    return 1;
}

void init() {
    ::init();
    if(environment(this_object()) != this_player()) return;
    add_action("wear", "wear");
    add_action("do_remove", "remove");
    add_action("illuminate", "illuminate");
}
 
void create() {
    ::create();
    set_vendor_type("armour");
    armour_save = ([]);
    armour_static = ([]);
}
 
int wear(string str) {
    mixed *limbs;
    string ret, what, where, ashort;
    int i, j;
 
    if(!str) return notify_fail("Wear what?\n");
    if(!id(what = str) && sscanf(str, "%s on %s", what, where) != 2) {
        if(parse_objects(this_player(), str) != this_object()) {
            notify_fail("You don't have that!\n");
            return 0;
        }
    }
    else if(!id(what) && parse_objects(this_player(), what) != this_object()) {
        notify_fail("You don't have that!\n");
        return 0;
    }
    if(query_worn()) {
        message("my_action", "You are already wearing that!", this_player());
        return 1;
    }
    switch(armour_fits_wearer(this_player())) {
    case 0:
        message("my_action",
            "Your massive dragon form cannot fit into this armor.",
            this_player());
        return 1;
    case -1:
        message("my_action",
            "This armor is sized for a dragon. You cannot wear it in your current form.",
            this_player());
        return 1;
    }
    i = sizeof(limbs = query_limbs());
    while(i--) {
        if(stringp(limbs[i])) continue;
        if((j=member_array(where, limbs[i])) != -1) limbs[i] = limbs[i][j];
        else if(where) {
          message("my_action", "You cannot wear this on your "+where+".",
            this_player());
          return 1;
        }
        else {
          message("my_action", "You must specify which limb you want this "
          "on.", this_player());
          return 1;
        }
    }
    if((string)query_type() == "body armour" &&
       member_array("whole_body", (string *)this_player()->query_limbs()) != -1)
        limbs = ({ "whole_body" });
    if(ret = (string)this_player()->equip_armour_to_limb(this_object(),limbs)){
        if(ret == "NO") return 1;
        message("my_action", ret, this_player());
        return 1;
    }
    /* The limbs now hold the armour: record the wearer before any message,
       so a message error can never leave the limbs set and the armour
       unset. An NPC can wear before it is placed in a room (no
       environment), so the room message is only sent when there is a room.
       ashort is taken before "worn by" is set, so the text is unchanged
       (no " (worn)" suffix). */
    ashort = query_short();
    armour_static["worn by"] = this_player();
    armour_static["actual limbs"] = limbs;
    if(functionp(armour_static["wear"])) {}
    else if(stringp(armour_static["wear"]))
      message("my_action", armour_static["wear"], this_player());
    else message("my_action", "You wear "+ashort+".", this_player());
    if(environment(this_player()))
      message("other_action", (string)this_player()->query_cap_name()+
        " wears "+(string)this_player()->query_possessive()+" "+bare_short(ashort)+
        ".", environment(this_player()), ({ this_player() }));
    /* defaults1-20261201 (owner decision N10, PLACEHOLDER): power armor shows one green HUD line once worn, after
       the suit's own wear text (call_out 0 runs after the subclass's wear() has printed it). */
    if(query_property("power_armor")) call_out("show_hud_line", 0, this_player());
    return 1;
}

void show_hud_line(object who) {
    if(who && query_worn() == who) catch("/cmds/mortal/_hud"->show_hud(who));
}
 
int do_remove(string str) {
    if(!str) return notify_fail("Remove what?\n");
    if(!id(str) && parse_objects(this_player(), str) != this_object()) {
        notify_fail("You don't have that!\n");
        return 0;
    }
    if(!query_worn()) {
        message("my_action", "You are not wearing that!", this_player());
        return 1;
    }
	if(functionp(armour_static["unwear"])){
		if(!((*armour_static["unwear"])())) return 1;
	}
    unwear();
    return 1;
}
 
int illuminate(string str) {
    int heure;
 
    if(!query_property("magic item") || 
      member_array("illuminate", query_property("magic item")) == -1) return 0;
    if(!str || !id(str)) {
        notify_fail("Illuminate what?\n");
        return 0;
    }
    heure = 5*((int)this_player()->query_stats("wisdom")) +
      (int)this_player()->query_skill("conjuring");
    if(heure < 20) heure = 20;
    if((int)this_player()->query_mp() < heure/10) {
        write("Too low on magic power.\n");
        return 1;
    }
    this_player()->add_mp(-(heure/10));
    write("Your "+query_name()+" begins to glow.\n");
    say(this_player()->query_cap_name()+"'s "+query_name()+" begins to
glow.\n");
    environment(this_object())->add_property("light",
      (armour_static["lit"] = 1+random(3)));
    call_out("extinguish_glow", heure);
    return 1;
}
 
void unwear() {
    object who;
    string ashort;

    /* Clear both sides (limbs and armour) before any message, for the same
       reason as wear(). ashort is taken while still worn, so the text keeps
       its " (worn)" suffix exactly as before. */
    who = armour_static["worn by"];
    ashort = query_short();
    if(who) who->remove_armour_from_limb(this_object(),
      armour_static["actual limbs"]);
    map_delete(armour_static, "worn by");
    map_delete(armour_static, "actual limbs");
    if(!who) return;
    if(stringp(armour_static["unwear"]))
      message("my_action", armour_static["unwear"], who);
    else message("my_action", "You remove your "+bare_short(ashort)+".", who);
    if(environment(who))
      message("other_action", (string)who->query_cap_name()+
        " removes "+(string)who->query_possessive()
        +" "+query_name()+".", environment(who), ({ who }));
}
 
/* armtext-20261130: the short without its leading article and its " (worn)" suffix, for the possessive messages
   ("Tcarry wears his leather jacket.", "You remove your brass companion token."). Shorts carry their own article
   ("a leather jacket"), so "his " + short read "his a leather jacket", and a worn short ended in " (worn)". */
static string bare_short(string s) {
    string low;

    if(!s) return "";
    if(strlen(s) > 7 && s[<7..] == " (worn)") s = s[0..<8];
    low = lower_case(s);
    if(strlen(low) > 2 && low[0..1] == "a ") return s[2..];
    if(strlen(low) > 3 && low[0..2] == "an ") return s[3..];
    if(strlen(low) > 4 && low[0..3] == "the ") return s[4..];
    return s;
}

void extinguish_glow() {
    if(!this_object()) return;
    if(!armour_static["lit"]) return;
    if(living(environment(this_object()))) {
        tell_object(environment(this_object()),"The magic glow of your
"+query_name()+" fades away.\n");
        tell_room(environment(environment(this_object())),
environment(this_object())->query_cap_name()+"'s "+query_name()+
          "magic glow fades away.\n", ({environment(this_object()) }) );
    }
    else tell_room(environment(this_object()), "The magic glow of the "+
      query_name()+" fades away.\n");
    environment(this_object())->add_property("light", -armour_static["lit"]);
    map_delete(armour_static, "lit");
}
 
void unequip() { if(armour_static["worn by"]) unwear(); }
 
void set_not_equipped() {
    if(query_worn()) map_delete(armour_static, "worn by");
    if(armour_static["actual limbs"]) map_delete(armour_static, "actual limbs");}
 
int remove() {
    if(armour_static && armour_static["lit"]) {
      if(environment(this_object()))
        environment(this_object())->add_property("light",-armour_static["lit"]);
        map_delete(armour_static, "lit");
    }
    unequip();
    return ::remove();
}
 
int move(mixed dest) {
    int x;
 
    if(armour_static["lit"])
      environment(this_object())->add_property("light", -armour_static["lit"]);
    x = ::move(dest);
    if(armour_static["lit"])
      environment(this_object())->add_property("light", armour_static["lit"]);
    if(x == MOVE_OK) unequip();
    return x;
}
 
void set_ac(int x) { armour_save["ac"] = x; }
 
void set_illuminate(int x) { set_property("magic item", ({ "illuminate" })); }
 
void set_limbs(mixed *borg) { armour_save["possible limbs"] = borg; }
 
void set_wear(mixed val) {
    armour_static["wear"] = val;
}
 
void set_remove(mixed val) {
    armour_static["unwear"] = val;
}
 
void set_type(string str) { armour_save["type"] = str; }
 
int query_ac() { return armour_save["ac"] + query_property("enchantment"); }
 
mixed *query_limbs() { return armour_save["possible limbs"]; }
 
mixed query_wear() { return armour_static["wear"]; }
 
mixed query_unwear() { return armour_static["unwear"]; }
 
string query_type() { return armour_save["type"]; }
 
object query_worn() { return armour_static["worn by"]; }
 
 
string query_short() {
    if(!armour_static["worn by"]) return ::query_short();
    else return ::query_short()+" (worn)";
}
 
string query_long(string str) {
    string ret;
    int i;
    if(!armour_static["worn by"]) return ::query_long(str);
    else {
        ret = ::query_long(str);
        i = sizeof(armour_static["actual limbs"]);
        ret += "Worn on: "+armour_static["actual limbs"][--i];
        if(i>-1) while(i--) ret += ", "+armour_static["actual limbs"][i];
        ret += ".\n";
        return ret;
    }
}
 
string *query_actual_limbs() { return armour_static["actual limbs"]; }
 
int is_armour() { return 1; }
 
void set_struck(mixed val) {
    armour_static["struck"] = val;
}

mixed query_struck() { return armour_static["struck"]; }
