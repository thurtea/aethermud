/* /cmds/adm/_setocc.c
   Give an OCC to a finished character that has none (admin route).
   RP-Wizards use the RP-Wiz skill tool, option 8. Both go through
   RIFTS_START_D->assign_occ(), which checks eligibility, refuses a
   character that already has an OCC, and grants only the OCC package
   (no second ID card or base kit). (occ-assign-20261121) */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

int cmd_setocc(string str) {
    string name, occ;
    object target;
    mapping res;
    string *lines;
    int i;

    if(!admin_wizp(this_player())) {
        write("Access denied.\n");
        return 1;
    }
    if(!str || sscanf(str, "%s %s", name, occ) != 2) {
        write("Syntax: setocc <player> <occ_name>\n"
              "Example: setocc bob headhunter\n");
        return 1;
    }
    name   = lower_case(name);
    occ    = lower_case(occ);
    target = find_player(name);
    if(!target) {
        write("Player '" + capitalize(name) + "' is not online.\n");
        return 1;
    }
    res = (mapping)RIFTS_START_D->assign_occ(target, occ);
    lines = (string *)res["lines"];
    for(i = 0; i < sizeof(lines); i++) write(lines[i]);
    if(res["ok"])
        tell_object(target, "%^YELLOW%^You have been given the " +
            capitalize(occ) + " OCC by " +
            (string)this_player()->query_cap_name() + ".%^RESET%^\n" +
            implode((string *)res["player"], "\n") + "\n");
    return 1;
}

void help() {
    write("Syntax: setocc <player> <occ_name>\n\n"
          "Gives an OCC to an online character who finished creation without\n"
          "one. Checks race/RCC, unlock, Coalition alignment and attribute\n"
          "requirements. Grants the OCC skills, powers, equipment and credits\n"
          "once; never repeats the starting kit and never replaces an OCC the\n"
          "character already has. RP-Wizards: RP-Wiz skill tool, option 8.\n"
          "Example: setocc bob headhunter\n"
          "Restricted to admin wizards.\n");
}
