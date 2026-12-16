// /cmds/mortal/_skills.c
// Displays player skills grouped by category.

#include <std.h>
#include <daemons.h>

inherit DAEMON;

// Convert string to uppercase for category headers.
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

#define SCREEN_WIDTH 78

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

/* Percentage used for skill rolls: base level plus any bonus. */
private int skill_pct(string sname) {
    return (int)this_player()->query_skill(sname);
}

/* One cell: full name, padded to the category's longest name, then the  */
/* percentage. "*" marks a mastered skill (98% or more).                 */
private string skill_cell(string sname, int width) {
    int pct;

    pct = skill_pct(sname);
    /* bonusskills-20261201 (C5): a bonus skill has no percentage; it is shown as held. */
    if(pct <= 0 && (int)RIFTS_SKILLS_D->holds_bonus_skill(this_player(), sname))
        return sprintf("  %-*s %s", width, capitalize(sname), "held ");
    return sprintf("  %-*s %3d%%%s", width, capitalize(sname), pct,
                   pct >= 98 ? "*" : " ");
}

/* Two cells per row when two full-width cells fit on the screen, */
/* otherwise one per row. Names are never cut.                    */
private void write_skill_columns(string *names) {
    int i, width, two;

    if(!names || !sizeof(names)) return;
    names = sort_array(names, 1);
    width = 0;
    for(i = 0; i < sizeof(names); i++)
        if(strlen(names[i]) > width) width = strlen(names[i]);
    two = (2 * (2 + width + 1 + 5) <= SCREEN_WIDTH);
    for(i = 0; i < sizeof(names); i++) {
        if(two && i + 1 < sizeof(names)) {
            write(skill_cell(names[i], width) + skill_cell(names[i + 1], width));
            i++;
        }
        else write(skill_cell(names[i], width));
    }
}

// ── Rifts skill display ──────────────────────────────────────────────────────

static void show_rifts_skills() {
    string *all_skills;
    string *ordered_cats;
    string *extra_cats;
    mapping cat_map;
    string hth;
    string active_lang;
    mapping sdata;
    int i, j, shown;
    string sname, cat;
    string *cat_skills;
    mapping langs;
    string *lnames;

    // H2H type (stored by rifts_start_d when granting)
    hth         = (string)this_player()->getenv("rifts_hth");
    active_lang = (string)LANGUAGE_D->query_active(this_player());
    if(!active_lang || active_lang == "") active_lang = "American";

    all_skills = (string *)RIFTS_SKILLS_D->query_player_skills(this_player());
    if(!all_skills) all_skills = ({});

    // Build category buckets
    cat_map = ([]);
    shown = 0;
    for(i = 0; i < sizeof(all_skills); i++) {
        sname = all_skills[i];
        // Skip raw combat bonuses (shown in score)
        if(sname == "melee" || sname == "attack" || sname == "defense") continue;
        // A skill set to 0 (setskill ... 0) is not a known skill,
        /* except a held C5 bonus skill, which has no percentage (bonusskills-20261201). */
        if(skill_pct(sname) <= 0 &&
           !(int)RIFTS_SKILLS_D->holds_bonus_skill(this_player(), sname)) continue;
        shown++;
        sdata = (mapping)RIFTS_SKILLS_D->query_rifts_skill(sname);
        cat   = sdata ? (string)sdata["category"] : "other";
        if(!cat || !sizeof(cat)) cat = "other";
        if(!cat_map[cat]) cat_map[cat] = ({ sname });
        else cat_map[cat] = cat_map[cat] + ({ sname });
    }

    /* fixes-20261201 (probe grants2, run suite-20261201-023805-189cc0): rogue, science, trade, creative,
       electrical, domestic and psionic skills were counted in 'Known skills' but never printed, because only
       these ten categories were listed. All sixteen categories of daemon/rifts_skills.c are listed now, and
       any category not named here is still shown, after them. */
    ordered_cats = ({ "weapons", "pilot", "military", "espionage",
                      "survival", "physical", "medical", "technical",
                      "electrical", "science", "rogue", "trade",
                      "creative", "domestic", "psionic", "lore" });
    extra_cats = keys(cat_map) - ordered_cats - ({ "other" });
    if(sizeof(extra_cats)) ordered_cats += sort_array(extra_cats, 1);
    ordered_cats += ({ "other" });

    write("%^BOLD%^=== SKILLS: " + (string)this_player()->query_cap_name() +
          " ===%^RESET%^");
    write("");

    // H2H section
    if(hth && sizeof(hth)) {
        write("%^BOLD%^COMBAT%^RESET%^");
        write(sprintf("  %-36s %s", "Hand to Hand " + hth, "[innate]"));
        write("");
    }

    // Categorised skills
    for(j = 0; j < sizeof(ordered_cats); j++) {
        cat       = ordered_cats[j];
        cat_skills = (string *)cat_map[cat];
        if(!cat_skills || !sizeof(cat_skills)) continue;

        write("%^BOLD%^" + str_upper(cat) + "%^RESET%^");
        write_skill_columns(cat_skills);
        write("");
    }

    // Language section
    write("%^BOLD%^LANGUAGE%^RESET%^");
    /* rpgrant-20261125: real percentages from the language daemon (this
       used to print a fixed 98% for the active language only). */
    langs = (mapping)LANGUAGE_D->query_known(this_player());
    if(!mapp(langs) || !sizeof(langs))
        write(sprintf("  %-36s", active_lang + " (active)"));
    else {
        lnames = sort_array(keys(langs), 1);
        for(i = 0; i < sizeof(lnames); i++)
            write(sprintf("  %-36s %d%%", lnames[i] +
                  (lnames[i] == active_lang ? " (active)" : ""), langs[lnames[i]]));
    }

    // Summary
    write("");
    write("Known skills: " + shown);
    write("* = mastered (98% or more). held = a bonus skill with no percentage.");
    write("pskills shows your skill list, sskills what you can pick, skills <category> a category.");
    ask_line(this_player());
}

// ── Standard Nightmare display ───────────────────────────────────────────────

static void show_standard_skills() {
    string *attack, *weapon, *decep, *mag;
    int i;

    attack = ({ "melee", "attack", "defense", "double wielding" });
    weapon = ({ "knife", "blade", "blunt", "two handed", "projectile" });
    decep  = ({ "locks", "stealth", "murder", "stealing", "bargaining" });
    mag    = ({ "faith", "healing", "conjuring", "magic attack", "magic defense" });

    write("You have the following learned attributes:");
    write(arrange_string("Combat", 22) + arrange_string("Weapons", 17) +
          arrange_string("Deception", 17) + "Magic");
    write("--------------------------------------------------------------------------");
    for(i = 0; i < 5; i++) {
        message("Ninfo", (i < 4 ? arrange_string(attack[i], 16) + ": " :
            arrange_string(" ", 16) + "  "), this_player());
        message("Ninfo", arrange_string(i > 3 ? " " :
            "" + (int)this_player()->query_base_skill(attack[i]), 4), this_player());
        message("Ninfo", arrange_string(weapon[i], 11) + ": ", this_player());
        message("Ninfo", arrange_string(
            "" + this_player()->query_base_skill(weapon[i]), 4), this_player());
        message("Ninfo", arrange_string(decep[i], 11) + ": ", this_player());
        message("Ninfo", arrange_string(
            "" + this_player()->query_base_skill(decep[i]), 4), this_player());
        message("Ninfo", arrange_string(mag[i], 15) + ": ", this_player());
        message("Ninfo", arrange_string(
            "" + this_player()->query_base_skill(mag[i]), 4) + "\n", this_player());
    }
}

/* skillview-20261207: 'skills <category>' lists every skill in a category, marked with the character's
   percentage, 'held', or '-' when not known. */
static int show_category(string cat) {
    object tp;
    string *names, *cats, *labels;
    int i;

    tp = this_player();
    cat = lower_case(cat);
    cats = (string *)RIFTS_SKILLS_D->query_skill_categories();
    if(member_array(cat, cats) == -1) {
        write("No such skill category. Categories: " + implode(cats, ", ") + ".");
        return 1;
    }
    names = (string *)RIFTS_SKILLS_D->query_skills_by_category(cat);
    if(!names || !sizeof(names)) {
        write("No skills found in category: " + cat + ".");
        return 1;
    }
    names = sort_array(names, 1);
    labels = ({});
    for(i = 0; i < sizeof(names); i++) labels += ({ marked(tp, names[i]) });
    write("%^BOLD%^" + str_upper(cat) + "%^RESET%^");
    write(format_page(labels, 2));
    write("- = not known. pskills and sskills show your skill list and what you can pick.");
    ask_line(tp);
    return 1;
}

// ── Command entry ─────────────────────────────────────────────────────────────

int cmd_skills(string str) {
    if(this_player()->query_ghost()) {
        notify_fail("You cannot do that in an immaterial state.\n");
        return 0;
    }
    if((int)RIFTS_D->is_rifts_race((string)this_player()->query_race())) {
        if(str && sizeof(str)) return show_category(str);
        show_rifts_skills();
        return 1;
    }
    if(str) return 0;
    show_standard_skills();
    return 1;
}

void help() {
    write("Syntax: skills\n        skills <category>\n\n"
          "Rifts characters: shows all skills grouped by category; skills <category> lists one category\n"
          "with the skills you know marked. pskills and sskills show your skill list and what you can pick.\n"
          "Other characters: shows numeric skill levels in Combat/Weapons/Deception/Magic.\n"
    );
}
