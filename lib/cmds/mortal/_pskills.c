/* /cmds/mortal/_pskills.c
   Display primary OCC skills -- those granted automatically by the OCC.
   Syntax: pskills */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

private string str_upper(string s) {
    string r;
    int i, c;
    r = "";
    for(i = 0; i < sizeof(s); i++) {
        c = s[i];
        if(c >= 'a' && c <= 'z') c -= 32;
        r += sprintf("%c", c);
    }
    return r;
}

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

int cmd_pskills(string str) {
    object tp;
    mapping src, data, cat_map, sdata;
    string *base_skills, *ordered_cats, *cat_skills, *labels;
    string sname, cat, hth;
    int i, j, missing;

    tp = this_player();
    if(tp->query_ghost()) {
        notify_fail("You cannot do that in an immaterial state.\n");
        return 0;
    }
    if(!(int)RIFTS_D->is_rifts_race((string)tp->query_race())) {
        write("Primary skills only apply to Rifts characters.\n");
        return 1;
    }
    src = skill_list_source(tp);
    if(!src) {
        no_list(tp);
        return 1;
    }
    data = (mapping)src["data"];
    base_skills = (string *)data["base_skills"];
    if(!base_skills || !sizeof(base_skills)) {
        write("Your " + (string)src["label"] + " list has no primary skills.");
        ask_line(tp);
        return 1;
    }
    hth = (string)tp->getenv("rifts_hth");
    cat_map = ([]);
    for(i = 0; i < sizeof(base_skills); i++) {
        sname = base_skills[i];
        if(sname == "melee" || sname == "attack" || sname == "defense") continue;
        sdata = (mapping)RIFTS_SKILLS_D->query_rifts_skill(sname);
        cat = sdata ? (string)sdata["category"] : "other";
        if(!cat || !sizeof(cat)) cat = "other";
        if(!cat_map[cat]) cat_map[cat] = ({ sname });
        else cat_map[cat] = cat_map[cat] + ({ sname });
    }
    ordered_cats = ({ "weapons", "pilot", "military", "espionage", "survival", "physical", "medical",
                      "technical", "electrical", "science", "rogue", "trade", "creative", "domestic",
                      "psionic", "lore" });
    ordered_cats += sort_array(keys(cat_map) - ordered_cats - ({ "other" }), 1) + ({ "other" });

    write("%^BOLD%^=== PRIMARY SKILLS: " + str_upper((string)src["label"]) + " ===%^RESET%^");
    write("");
    if(hth && sizeof(hth)) {
        write("%^BOLD%^COMBAT%^RESET%^");
        write(sprintf("  %-36s %s", "Hand to Hand " + hth, "[primary]"));
        write("");
    }
    missing = 0;
    for(j = 0; j < sizeof(ordered_cats); j++) {
        cat = ordered_cats[j];
        cat_skills = (string *)cat_map[cat];
        if(!cat_skills || !sizeof(cat_skills)) continue;
        cat_skills = sort_array(cat_skills, 1);
        labels = ({});
        for(i = 0; i < sizeof(cat_skills); i++) {
            labels += ({ marked(tp, cat_skills[i]) });
            if(!knows_skill(tp, cat_skills[i])) missing++;
        }
        write("%^BOLD%^" + str_upper(cat) + "%^RESET%^");
        write(format_page(labels, 2));
        write("");
    }
    write("Primary skills on your list: " + sizeof(base_skills) + ", not yet known: " + missing + ".");
    write("- = on your list but not known yet. held = a bonus skill with no percentage.");
    ask_line(tp);
    return 1;
}

void help() {
    message("help",
        "Syntax: pskills\n\n"
        "Lists the primary skills of your skill list: your O.C.C.'s, or, with no O.C.C., your Race/RCC's own list\n"
        "when the game has one. Each shows your percentage, 'held', or '-' when you do not know it yet.\n"
        "Ask for a skill with skillrequest (with an O.C.C.) or by telling a wizard.\n\n"
        "See also: sskills, skills, skillrequest, tell, occs",
        this_player());
}
