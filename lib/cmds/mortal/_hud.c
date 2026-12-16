/* /cmds/mortal/_hud.c
   defaults1-20261201 (owner decision N10, 2026-12-01): the power armor HUD line.
   PLACEHOLDER, not recreated from RiftsMUD 2.1: the owner remembers a green HUD while wearing power armor but not
   its text; this one line is a working default the owner adjusts in game. It is sent with message class "pa_hud",
   which the color policy in std/user.c shows in green (and nothing else).
   Syntax: hud   (shows the line again while a power armor suit is worn; std/armour.c shows it once on wearing) */

#include <std.h>

inherit DAEMON;

private string bare(string s) {
    if(!s) return "power armor";
    /* the short of worn armor ends in " (worn)" (run suite-20261201-171204-b64f1e showed it in the HUD line) */
    if(strlen(s) > 7 && s[strlen(s)-7..] == " (worn)") s = s[0..strlen(s)-8];
    if(strlen(s) > 2 && s[0..1] == "a ") return s[2..];
    if(strlen(s) > 3 && s[0..2] == "an ") return s[3..];
    if(strlen(s) > 4 && s[0..3] == "the ") return s[4..];
    return s;
}

object worn_power_armor(object who) {
    object *inv;
    int i;

    if(!who) return 0;
    inv = all_inventory(who);
    for(i = 0; i < sizeof(inv); i++)
        if(inv[i] && (int)inv[i]->query_property("power_armor") &&
           (object)inv[i]->query_worn() == who) return inv[i];
    return 0;
}

string hud_line(object who) {
    object pa;

    pa = worn_power_armor(who);
    if(!pa) return 0;
    return sprintf("[HUD] %s | Armor MDC %d/%d | HP %d/%d S.D.C. %d/%d",
        bare((string)pa->query_short()),
        (int)pa->query_property("current_armor_mdc"), (int)pa->query_property("armor_mdc"),
        (int)who->query_stats("rifts_hp"), (int)who->query_stats("max_rifts_hp"),
        (int)who->query_stats("SDC"), (int)who->query_stats("max_SDC"));
}

int show_hud(object who) {
    string line;

    line = hud_line(who);
    if(!line) return 0;
    message("pa_hud", line, who);
    return 1;
}

int cmd_hud(string str) {
    if(!show_hud(this_player()))
        write("You are not wearing power armor.\n");
    return 1;
}

void help() {
    write("Syntax: hud\n\n"
          "While you wear power armor, shows its heads-up display line: the suit,\n"
          "its armor M.D.C. and your own H.P. and S.D.C. The line also appears once\n"
          "when you put the suit on.\n");
}
