/* /cmds/adm/_setskill.c
   Set a Rifts skill percentage on an online player. */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

int cmd_setskill(string str) {
    string name, rest, skill, num;
    int pct, i;
    object target;

    if(!creatorp(this_player())) {
        write("Access denied.\n");
        return 1;
    }
    /* <player> <skill name, may have spaces> <percentage>. The skill name
       is everything between the first and the last word, so multi-word
       skills such as wp energy rifle work, with or without quotes. */
    if(!str || sscanf(str, "%s %s", name, rest) != 2 ||
       (i = strsrch(rest, " ", -1)) < 1) {
        write("Syntax: setskill <player> <skill name> <percentage>\n"
              "Example: setskill bob wp energy rifle 65\n");
        return 1;
    }
    skill = rest[0..i-1];
    num = rest[i+1..];
    if(sscanf(num, "%d", pct) != 1 || sprintf("%d", pct) != num) {
        write("The percentage must be a number. Example: setskill bob tracking 55\n");
        return 1;
    }
    skill = lower_case(replace_string(skill, "\"", ""));
    name  = lower_case(name);
    target = find_player(name);
    if(!target) {
        write("Player '" + capitalize(name) + "' is not online.\n");
        return 1;
    }
    if(!mapp(RIFTS_SKILLS_D->query_rifts_skill(skill)))
        write("Note: '" + skill + "' is not in the Rifts skill table.\n");
    if(pct < 0)   pct = 0;
    if(pct > 98)  pct = 98;
    if(pct == 0)
        RIFTS_SKILLS_D->remove_skill(target, skill);
    else if((int)target->query_skill(skill) > 0)
        RIFTS_SKILLS_D->set_skill_pct(target, skill, pct);
    else
        RIFTS_SKILLS_D->grant_skill(target, skill, pct);
    write("Set " + capitalize(name) + "'s " + skill + " to " + pct + "%.\n");
    tell_object(target,
        "%^YELLOW%^Your " + capitalize(skill) +
        " skill has been set to " + pct + "%.%^RESET%^\n");
    return 1;
}

void help() {
    write("Syntax: setskill <player> <skill name> <percentage>\n\n"
          "Set a named Rifts skill on an online player, 0-98 percent.\n"
          "The skill name may have spaces. 0 removes the skill.\n"
          "Examples: setskill bob tracking 55\n"
          "          setskill bob wp energy rifle 40\n"
          "Restricted to wizards.\n");
}
