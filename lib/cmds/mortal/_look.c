/*      
 *      /bin/user/_look.c
 *      from the Nightmare mudlib
 *      the command to look at stuff so that you might see!
 *      written by Descartes of Borg 16 january 1993
 *      based on the _look.c from the TMI mudlib
 *      modified by Bohemund 16 march 1994
 *        - some fixes for the sky
 */

#include <daemons.h>
#include <std.h>

inherit DAEMON;
 
int examine_object(string str);
void look_msg(object ob, string str);
 
int cmd_look(string str) {
  string tmp;
  
  if(stringp(str)) {
    if(sscanf(str, "in %s", tmp) == 1 || sscanf(str, "at %s", tmp) == 1)
      return examine_object(tmp);
    else return examine_object(str);
  }
  this_player()->describe_current_room(1);
  return 1;
}
 
int examine_object(string str) {
  object ob;
  object *obs, ob_list;
  string gold;
  int i;
 
  if(!str) return 0;
  ob = environment(this_player());
  if(effective_light(this_player()) < 1 && str != "sky") {
    write("It is too dark.");
    return 1;
  }
  if(total_light(this_player()) < 1) write("It is dark.");
  if(ob->id(str)) {
    look_msg(ob, str);
    message("room_description", (string)ob->query_long(str), this_player());  /* spacing-20261127 */
    return 1;
  }
  ob = present(str, ob);
  if(!ob) ob = present(str, this_player());
  if(ob) {
    look_msg(ob, str);
    message("room_description", (string)ob->query_long(str), this_player());  /* spacing-20261127 */
    /* guidespells2-20261210: Fool's Gold; a viewer who saves sees through it */
    if(ob->query_property("fools_gold") &&
       (gold = (string)call_other("/daemon/rifts_spells_d", "fools_gold_note", ob, this_player())))
      message("room_description", gold, this_player());
    return 1;
  }
  write("You do not notice that here.");
  return 1;
}
 
/* Lower-case the article of a display name used mid-sentence. */
static string mid(string s) {
  if(s && (s[0..1] == "A " || s[0..2] == "An ")) return lower_case(s[0..0]) + s[1..];
  return s;
}

/* comms-20261122: one line per bystander, built from what THAT bystander
   sees of both characters (the old single say() used two other viewers'
   knowledge and capitalized "A" mid-sentence). */
void look_msg(object ob, string str) {
  object who, *inv;
  string who_name;
  int i;

  if((int)this_player()->query_invis()) return;
  who = this_player();
  if(ob == who) return;
  if(living(ob)) {
    inv = all_inventory(environment(who));
    for(i = 0; i < sizeof(inv); i++) {
      if(!inv[i] || !living(inv[i]) || inv[i] == who || inv[i] == ob) continue;
      tell_object(inv[i], (string)who->query_display_name(inv[i]) + " looks over " +
        mid((string)ob->query_display_name(inv[i])) + ".");
    }
    tell_object(ob, (string)who->query_display_name(ob) + " looks you over.");
  }
  else {
    who_name = (string)who->query_display_name(0);
    inv = all_inventory(environment(who));
    for(i = 0; i < sizeof(inv); i++) {
      if(!inv[i] || !living(inv[i]) || inv[i] == who) continue;
      tell_object(inv[i], (string)who->query_display_name(inv[i]) + " looks over the " + str + ".");
    }
  }
}
 
void help() {
  write("Command: look\nSyntax: look [at object]\n"
        "If no object is specified this command makes you look "
        "around the room.  If an object is specified it lets you "
        "examine the object more closely.\n"
        "See also: describe, lines, ansi, autowrap, brief\n");
}
