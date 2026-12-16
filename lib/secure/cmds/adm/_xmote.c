/*    /cmds/adm/_xmote.c
 *    from the Nightmare Mudlib 3.2
 *    a promote/demote style command for use with the Nightmare system
 *    created by Descartes of Borg 940124
 */

#include <std.h>
#include <daemons.h>
#include <security.h>

inherit DAEMON;
 
int cmd_xmote(string str) {
    string pos, nom, rest;
    object ob;
    int lev, ok;

    if(!archp(previous_object())) return 0;
    if(!str || sscanf(str, "%s %s", nom, rest) != 2)
      return notify_fail("Usage: xmote <player> <position>\n"
                         "       xmote <player> <level>\n"
                         "       xmote <player> <level> <position>\n");
    nom = lower_case(nom);
    pos = 0;
    lev = 0;
    if(sscanf(rest, "%d %s", lev, pos) != 2) {
        pos = 0;
        if(sscanf(rest, "%d", lev) != 1 || sprintf("%d", lev) != rest) {
            lev = 0;
            pos = rest;
        }
    }
    if(pos) pos = lower_case(pos);
    ob = find_player(nom);
    if(ob) {
        ok = 1;
        /* Level-only change on another admin needs a head arch (same
           target rule as set_position()). */
        if(!pos && lev && ob != this_player() && admin_wizp(ob) &&
           lower_case((string)this_player()->query_position()) != "head arch")
            ok = 0;
        if(ok && pos) ok = (int)ob->set_position(pos);
        if(ok && lev) ob->set_level(lev);
        if(ok) ob->save_player((string)ob->query_name());
    }
    else ok = (int)USERS_D->xmote(nom, pos, lev);
    log_file("xmote", sprintf("%s: %s -> %s%s%s by %s on %s.\n",
      ok ? "OK" : "REFUSED", nom, pos ? "position " + pos : "",
      (pos && lev) ? " and " : "", lev ? "level " + lev : "",
      (string)previous_object()->query_name(), ctime(time())));
    if(!ok) {
        message("info", sprintf("xmote refused: %s was not changed. Either "
          "the character does not exist, the position is unknown, or you may "
          "not set that rank.", capitalize(nom)), this_player());
        return 1;
    }
    message("info", sprintf("%s is now%s%s%s%s.", capitalize(nom),
      lev ? " level " + lev : "", (pos && lev) ? " and" : "",
      pos ? " position " + pos : "", ob ? "" : " (offline, saved)"),
      this_player());
    if(ob) message("info", sprintf("You have been xmoted to%s%s%s.",
      lev ? " level " + lev : "", (pos && lev) ? " and" : "",
      pos ? " position " + pos : ""), ob);
    return 1;
}

void help() {
    string txt;

    /* The full topic lives in /doc/help/wiz/xmote; show it here so
       'help xmote' always gives the complete text. */
    txt = read_file("/doc/help/wiz/xmote");
    if(txt) message("help", txt, this_player());
    else message("help", "Syntax: <xmote [player] ([level]) ([position])>\n\n"
      "Changes the level, position, or both of a player, online or "
      "offline.", this_player());
}
