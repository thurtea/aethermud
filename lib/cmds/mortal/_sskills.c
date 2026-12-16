/* /cmds/mortal/_sskills.c
   Show secondary/elective skills (those not in the OCC's base skill list).
   Syntax: sskills */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

#define SKILL_COLUMNS 4

private string compact_skill_label(string sname) {
    int pct;
    string s;

    pct = (int)this_player()->query_base_skill(sname);
    s = capitalize(sname);
    if(strlen(s) > 16) s = s[0..15];
    if(pct >= 98) s += "*";
    return s;
}

private void write_skill_columns(string *names) {
    string *labels;
    int i;

    if(!names || !sizeof(names)) return;
    labels = ({});
    for(i = 0; i < sizeof(names); i++)
        labels += ({ compact_skill_label(names[i]) });
    write(format_page(labels, SKILL_COLUMNS));
}

/* skillview-20261207 (owner decision 2026-12-07): the character's skill list. An O.C.C. character uses its O.C.C.
   entry in daemon/occ.c; a character with no O.C.C. uses its Race/RCC's own entry there when the game data has one.
   0 when there is no list (no list is ever invented). The same block is in _pskills.c, _sskills.c and _skills.c. */
private mapping skill_list_source(object who) {
    string occ, race;
    mapping d;

    occ = (string)who->getenv("rifts_occ");
    if(occ && sizeof(occ) && lower_case(occ) != "none") {
        d = (mapping)OCC_D->query_occ(lower_case(occ));
        return d ? ([ "label" : "O.C.C. " + capitalize(occ), "data" : d ]) : 0;
    }
    race = (string)who->query_race();
    if(!race || !sizeof(race)) return 0;
    d = (mapping)OCC_D->query_occ(lower_case(race));
    return d ? ([ "label" : "R.C.C. " + capitalize(race), "data" : d ]) : 0;
}

private int knows_skill(object who, string sname) {
    return (int)who->query_skill(sname) > 0 || (int)RIFTS_SKILLS_D->holds_bonus_skill(who, sname);
}

/* "Name 45%", "Name held" or "Name -" (on the list, not known). */
private string marked(object who, string sname) {
    int pct;

    pct = (int)who->query_skill(sname);
    if(pct > 0) return capitalize(sname) + " " + pct + "%";
    if((int)RIFTS_SKILLS_D->holds_bonus_skill(who, sname)) return capitalize(sname) + " held";
    return capitalize(sname) + " -";
}

private void ask_line(object who) {
    string occ;

    occ = (string)who->getenv("rifts_occ");
    if(occ && sizeof(occ) && lower_case(occ) != "none")
        write("To ask for a skill: skillrequest, or tell a wizard (tell <wizard> <request>).");
    else
        write("To ask for a skill: tell a wizard (tell <wizard> <request>). Type who to see who is on.");
}

private void no_list(object who) {
    write("Your Race/RCC (" + capitalize((string)who->query_race()) + ") has no skill list in the game data, "
          "so there is nothing listed to pick from.");
    ask_line(who);
}

private string pick_category(string c) {
    c = lower_case(c);
    if(c == "w.p.") return "weapons";
    if(c == "wilderness") return "survival";
    if(c == "pilot related") return "pilot";
    return c;
}

int cmd_sskills(string str) {
    object tp;
    string *all_skills, *base_skills, *secondary, *cats;
    mapping src, data;
    string sname;
    int i, j, found, picks, sec;

    tp = this_player();
    if(tp->query_ghost()) {
        notify_fail("You cannot do that in an immaterial state.\n");
        return 0;
    }
    if(!(int)RIFTS_D->is_rifts_race((string)tp->query_race())) {
        write("Secondary skills only apply to Rifts characters.\n");
        return 1;
    }
    all_skills = (string *)RIFTS_SKILLS_D->query_player_skills(tp);
    if(!all_skills) all_skills = ({});
    src = skill_list_source(tp);
    data = src ? (mapping)src["data"] : 0;
    base_skills = (data && data["base_skills"]) ? (string *)data["base_skills"] : ({});

    secondary = ({});
    for(i = 0; i < sizeof(all_skills); i++) {
        sname = all_skills[i];
        if(sname == "melee" || sname == "attack" || sname == "defense") continue;
        if(!knows_skill(tp, sname)) continue;
        found = 0;
        for(j = 0; j < sizeof(base_skills); j++)
            if(lower_case(base_skills[j]) == lower_case(sname)) { found = 1; break; }
        if(!found) secondary += ({ sname });
    }

    write(repeat_string("-", 50));
    write("  SECONDARY / ELECTIVE SKILLS YOU HAVE");
    write(repeat_string("-", 50));
    if(!sizeof(secondary)) write("  You have no secondary skills.");
    else {
        secondary = sort_array(secondary, 1);
        for(i = 0; i < sizeof(secondary); i++) secondary[i] = marked(tp, secondary[i]);
        write(format_page(secondary, 2));
    }
    write("Total secondary skills: " + sizeof(secondary));
    write("");
    if(!data) {
        no_list(tp);
        return 1;
    }
    picks = (int)data["occ_skill_picks"];
    sec = (int)data["secondary_skills"];
    cats = data["occ_skills"] ? (string *)data["occ_skills"] : ({});
    write("  YOU CAN PICK FROM (" + (string)src["label"] + ")");
    write(repeat_string("-", 50));
    if(picks > 0) {
        for(i = 0; i < sizeof(cats); i++) cats[i] = pick_category(cats[i]);
        write("  Elective skills: " + picks + ", from " +
              (sizeof(cats) ? implode(cats, ", ") : "any category") + ".");
    }
    if(sec > 0) write("  Secondary skills: " + sec + ", from any category.");
    if(picks <= 0 && sec <= 0) write("  Your list has no elective or secondary picks.");
    write("Type skills <category> to see a category, with the skills you know marked.");
    ask_line(tp);
    return 1;
}

void help() {
    message("help",
        "Syntax: sskills\n\n"
        "Shows the secondary and elective skills you have, then what your skill list lets you pick: your\n"
        "O.C.C.'s, or, with no O.C.C., your Race/RCC's own list when the game has one. skills <category>\n"
        "lists a category. Ask for a skill with skillrequest (with an O.C.C.) or by telling a wizard.\n\n"
        "See also: pskills, skills, skillrequest, tell",
        this_player());
}
