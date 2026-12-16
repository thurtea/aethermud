// /domains/adm/wiz_tools/rp_skill_tool.c
// RP Wizard Skill Tool -- grants/removes skills and languages for players.
// Carried in inventory. Usable by creatorp() rank (rp_wiz and above).

#include <std.h>
#include <daemons.h>

inherit OBJECT;

static private object selected_player;
static private string pending_action;
static private string *skill_page;
static private int skill_page_num;

private void show_skill_page();
private void show_menu();
private string canonical_language(string str);
void do_view_skills();
void do_grant_skill_entry();
void do_remove_skill_entry();
void do_grant_language_entry();
void do_remove_language_entry();
void do_view_queue();
void do_assign_occ_entry();

/* Re-checked at EVERY privileged step, not just when the menu opens:
   the CURRENT rank of the person typing, and that they still hold this
   tool. A demotion, or handing the tool on, ends further actions. */
private int tool_auth_ok() {
    object tp;

    tp = this_player();
    if(!tp || environment(this_object()) != tp || !(creatorp(tp) && (admin_wizp(tp) || rp_wizp(tp) || domain_wizp(tp)))) {
        if(tp) message("info", "The tool no longer responds to you.", tp);
        return 0;
    }
    return 1;
}

/* The player chosen earlier must still be online when the action runs. */
private int target_ok() {
    if(!selected_player || !objectp(selected_player) ||
       !interactive(selected_player)) {
        message("info", "The selected player is no longer online. "
            "Nothing was changed.", this_player());
        selected_player = 0;
        return 0;
    }
    return 1;
}

void create() {
    ::create();
    set_name("rp skill tool");
    set_id( ({ "rp skill tool", "skill tool", "rp_skill_tool",
               "rp-wiz skill tool", "tool", "rp tool" }) );
    set_short("an RP-Wiz skill tool");
    set_long(
        "A sleek silver datapad imprinted with skill management software.\n"
        "Allows RP Wizards to grant, view, and remove skills and languages\n"
        "from players, and to assign an OCC. For RP Wizard use only. Type: tool or rptool");
    set_mass(100);
    set_value(0);
    set_property("no_drop", 1);
    set_property("no_give", 1);
    set_invis(1);
}

mixed *query_auto_load() {
    return ({ base_name(this_object()), ({}) });
}

void init() {
    ::init();
    if(environment(this_object()) != this_player()) return;
    add_action("cmd_use_tool", "tool");
    add_action("cmd_use_tool", "rptool");
}

private void show_menu() {
    string pname;
    pname = (selected_player && objectp(selected_player))
          ? (string)selected_player->query_cap_name()
          : "(none)";
    write("\n=== RP SKILL TOOL === [Player: " + pname + "]");
    write(" 1. Select a player");
    write(" 2. View player skills");
    write(" 3. Grant a skill");
    write(" 4. Remove a skill");
    write(" 5. Grant a language");
    write(" 6. Remove a language");
    write(" 7. View skill request queue");
    write(" 8. Assign an OCC");
    write(" 0. Exit");
    write("Choice: ");
}

int cmd_use_tool(string str) {
    if(!admin_wizp(this_player()) && !rp_wizp(this_player()) &&
       !domain_wizp(this_player())) {
        write("The tool does not respond to you.\n");
        return 1;
    }
    if(!creatorp(this_player())) {
        write("The tool does not respond to you.\n");
        return 1;
    }
    pending_action = "";
    skill_page = ({});
    skill_page_num = 0;
    show_menu();
    input_to("handle_choice");
    return 1;
}

void handle_choice(string str) {
    int choice;
    if(!tool_auth_ok()) return;
    if(!str || !sizeof(str)) {
        write("Invalid choice.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    choice = to_int(str);
    switch(choice) {
    case 0: write("RP Skill Tool closed.\n"); return;
    case 1: write("Player name: "); input_to("select_player"); return;
    case 2: do_view_skills(); return;
    case 3: do_grant_skill_entry(); return;
    case 4: do_remove_skill_entry(); return;
    case 5: do_grant_language_entry(); return;
    case 6: do_remove_language_entry(); return;
    case 7: do_view_queue(); return;
    case 8: do_assign_occ_entry(); return;
    default:
        write("Invalid option.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
}

// ── Option 1: Select player ──────────────────────────────────────────────────

void select_player(string name) {
    object ob;
    if(!tool_auth_ok()) return;
    if(!name || !sizeof(name)) {
        write("Cancelled.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    ob = find_player(lower_case(name));
    if(!ob) {
        write("Player '" + capitalize(name) + "' not found online.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    selected_player = ob;
    write("Selected: " + (string)ob->query_cap_name() + "\n");
    show_menu();
    input_to("handle_choice");
}

// ── Option 2: View skills ────────────────────────────────────────────────────

void do_view_skills() {
    string *slist;
    mapping langs;
    string *lang_keys;
    string *tattoos;
    int i, pct;

    if(!selected_player || !objectp(selected_player)) {
        write("No player selected. Use option 1 first.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    write("\nSkills for " + (string)selected_player->query_cap_name() + ":");

    langs = (mapping)LANGUAGE_D->query_known(selected_player);
    lang_keys = keys(langs);
    if(sizeof(lang_keys)) {
        write(" [Languages]");
        for(i = 0; i < sizeof(lang_keys); i++) {
            pct = langs[lang_keys[i]];
            if(pct >= 98)
                write(sprintf(" %-34s %s [native]", lang_keys[i], "98%"));
            else
                write(sprintf(" %-34s %d%%", lang_keys[i], pct));
        }
    }

    slist = (string *)RIFTS_SKILLS_D->query_player_skills(selected_player);
    if(!slist) slist = ({});
    slist -= ({ "melee", "attack", "defense" });
    if(sizeof(slist)) {
        write(" [Skills]");
        for(i = 0; i < sizeof(slist); i++) {
            pct = (int)selected_player->query_base_skill(slist[i]);
            write(sprintf(" %-34s %d%%", slist[i], pct));
        }
    }

    tattoos = (string *)selected_player->query_property("tattoos");
    if(tattoos && sizeof(tattoos)) {
        write(" [Tattoos]");
        for(i = 0; i < sizeof(tattoos); i++)
            write(" " + tattoos[i]);
    }

    write("");
    show_menu();
    input_to("handle_choice");
}

// ── Option 3: Grant a skill ──────────────────────────────────────────────────

void do_grant_skill_entry() {
    if(!selected_player || !objectp(selected_player)) {
        write("No player selected. Use option 1 first.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    skill_page = ({
        "acrobatics", "advanced electronics", "basic electronics",
        "biology", "body building", "boxing", "camouflage",
        "chemistry", "climbing", "computer operation",
        "computer programming", "concealment", "demolitions",
        "detect ambush", "detect concealment", "disguise",
        "electronic countermeasures", "first aid", "fishing",
        "fly", "forgery", "gambling", "gymnastics", "holistic medicine",
        "horsemanship", "hunting", "impersonation", "intelligence",
        "interrogation", "land navigation", "lore demons and monsters",
        "lore magic", "lore psychic", "lore rifts and dimensions",
        "lore spirits", "mechanical engineer", "medical doctor",
        "meditation", "military etiquette", "navigation", "paramedic",
        "pathology", "pick locks", "pick pockets", "pilot automobile",
        "pilot boat", "pilot glitter boy", "pilot hovercraft",
        "pilot hovercycle", "pilot jet pack", "pilot power armor",
        "pilot robot", "pilot submersible", "prowl",
        "radio basic", "read sensory equipment", "research",
        "robot mechanics", "running", "safe-cracking",
        "streetwise", "surveillance", "swimming", "tactics",
        "tracking", "weapon systems", "weapons engineer",
        "wilderness survival", "wp archery", "wp blunt",
        "wp energy pistol", "wp energy rifle", "wp heavy weapons",
        "wp knife", "wp rifle", "wp sword", "wp vibroblade"
    });
    skill_page_num = 0;
    pending_action = "grant_skill";

    write("Available skills (type number or skill name, 'next'/'prev' to page):");
    show_skill_page();
    input_to("pick_skill");
}

private void show_skill_page() {
    int start, end_idx, i, total_pages;
    start = skill_page_num * 20;
    end_idx = start + 20;
    if(end_idx > sizeof(skill_page)) end_idx = sizeof(skill_page);
    total_pages = (sizeof(skill_page) + 19) / 20;
    write(sprintf("--- Page %d/%d ---", skill_page_num + 1, total_pages));
    for(i = start; i < end_idx; i++)
        write(sprintf(" %2d. %s", i + 1, skill_page[i]));
    write("Skill (number/name/next/prev): ");
}

void pick_skill(string str) {
    int choice;
    string skill_name, lang;

    if(!tool_auth_ok()) return;
    if(!target_ok()) return;
    if(!str || !sizeof(str)) {
        write("Cancelled.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    if(str == "next") {
        if((skill_page_num + 1) * 20 < sizeof(skill_page)) skill_page_num++;
        show_skill_page();
        input_to("pick_skill");
        return;
    }
    if(str == "prev") {
        if(skill_page_num > 0) skill_page_num--;
        show_skill_page();
        input_to("pick_skill");
        return;
    }
    choice = to_int(str);
    if(choice >= 1 && choice <= sizeof(skill_page))
        skill_name = skill_page[choice - 1];
    else
        skill_name = lower_case(str);

    if(!skill_name || !sizeof(skill_name)) {
        write("Invalid skill.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    /* rpgrant-20261125: "language <name>" typed here is a language, not a
       skill. Send it to the language system (same as option 5). */
    if(sizeof(skill_name) > 9 && skill_name[0..8] == "language ") {
        lang = canonical_language(skill_name[9..]);
        if(!lang) {
            write("Unknown language '" + skill_name[9..] + "'. Use option 5 to see the list.\n");
            show_menu();
            input_to("handle_choice");
            return;
        }
        write("That is a language: granting it as a language (same as option 5).");
        pending_action = "grant_language:" + lang;
        write("Percentage for " + lang + " (1-98): ");
        input_to("apply_language_pct");
        return;
    }
    /* rpgrant-20261125: a typed name must be a skill the skill daemon knows. */
    if(!mapp(RIFTS_SKILLS_D->query_rifts_skill(
          (string)RIFTS_SKILLS_D->normalize_skill(skill_name)))) {
        write("'" + skill_name + "' is not a known skill. Nothing was granted.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    pending_action = "grant_skill:" + skill_name;
    write("Percentage for " + skill_name + " (1-98): ");
    input_to("apply_skill_pct");
}

void apply_skill_pct(string str) {
    int pct;
    string skill_name;

    if(!tool_auth_ok()) return;
    if(!target_ok()) return;
    if(!str || !sizeof(str)) {
        write("Cancelled.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    pct = to_int(str);
    if(pct < 1 || pct > 98) {
        write("Percentage must be 1-98.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    sscanf(pending_action, "grant_skill:%s", skill_name);
    if(!skill_name || !sizeof(skill_name)) {
        write("Error: no skill selected.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    RIFTS_SKILLS_D->grant_skill(selected_player, skill_name, pct);
    RIFTS_SKILLS_D->set_skill_pct(selected_player, skill_name, pct);

    write("Granted " + skill_name + " at " + pct + "% to " +
          (string)selected_player->query_cap_name() + ".\n");
    tell_object(selected_player,
        "An RP wizard has granted you: " + skill_name +
        " (" + pct + "%)\n");

    catch(log_file("rp_wizard/skills",
        (string)this_player()->query_name() + " granted '" + skill_name +
        "' at " + pct + "% to " + (string)selected_player->query_name() +
        ": " + ctime(time()) + "\n"));

    show_menu();
    input_to("handle_choice");
}

// ── Option 4: Remove a skill ─────────────────────────────────────────────────

void do_remove_skill_entry() {
    string *slist;
    int i, pct;

    if(!selected_player || !objectp(selected_player)) {
        write("No player selected. Use option 1 first.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    slist = (string *)RIFTS_SKILLS_D->query_player_skills(selected_player);
    if(!slist) slist = ({});
    slist -= ({ "melee", "attack", "defense" });

    if(!sizeof(slist)) {
        write((string)selected_player->query_cap_name() + " has no skills.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    skill_page = slist;
    skill_page_num = 0;
    write("Current skills for " + (string)selected_player->query_cap_name() + ":");
    for(i = 0; i < sizeof(slist); i++) {
        pct = (int)selected_player->query_base_skill(slist[i]);
        write(sprintf(" %2d. %-34s %d%%", i + 1, slist[i], pct));
    }
    write("Remove which skill (number/name): ");
    input_to("pick_remove_skill");
}

void pick_remove_skill(string str) {
    int choice;
    string skill_name;

    if(!tool_auth_ok()) return;
    if(!target_ok()) return;
    if(!str || !sizeof(str)) {
        write("Cancelled.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    choice = to_int(str);
    if(choice >= 1 && choice <= sizeof(skill_page))
        skill_name = skill_page[choice - 1];
    else
        skill_name = lower_case(str);

    if(!skill_name || !sizeof(skill_name)) {
        write("Invalid.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    RIFTS_SKILLS_D->remove_skill(selected_player, skill_name);
    write("Removed " + skill_name + " from " +
          (string)selected_player->query_cap_name() + ".\n");
    tell_object(selected_player,
        "An RP wizard has removed: " + skill_name + "\n");

    catch(log_file("rp_wizard/skills",
        (string)this_player()->query_name() + " removed '" + skill_name +
        "' from " + (string)selected_player->query_name() +
        ": " + ctime(time()) + "\n"));

    show_menu();
    input_to("handle_choice");
}

// ── Option 5: Grant a language ───────────────────────────────────────────────

void do_grant_language_entry() {
    string *langs;
    int i;

    if(!selected_player || !objectp(selected_player)) {
        write("No player selected. Use option 1 first.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    langs = (string *)LANGUAGE_D->query_all_languages();
    skill_page = langs;
    skill_page_num = 0;

    write("Available languages:");
    for(i = 0; i < sizeof(langs); i++)
        write(sprintf(" %2d. %s", i + 1, langs[i]));
    write("Language (number/name): ");
    input_to("pick_grant_language");
}

void pick_grant_language(string str) {
    int choice;
    string lang_name;

    if(!tool_auth_ok()) return;
    if(!target_ok()) return;
    if(!str || !sizeof(str)) {
        write("Cancelled.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    choice = to_int(str);
    if(choice >= 1 && choice <= sizeof(skill_page))
        lang_name = skill_page[choice - 1];
    else
        lang_name = capitalize(lower_case(str));

    if(!lang_name || !sizeof(lang_name)) {
        write("Invalid.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    /* rpgrant-20261125: only languages the language daemon knows. */
    lang_name = canonical_language(lang_name);
    if(!lang_name) {
        write("Unknown language '" + str + "'. Nothing was granted.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    pending_action = "grant_language:" + lang_name;
    write("Percentage for " + lang_name + " (1-98): ");
    input_to("apply_language_pct");
}

void apply_language_pct(string str) {
    int pct, have;
    string lang_name;

    if(!tool_auth_ok()) return;
    if(!target_ok()) return;
    if(!str || !sizeof(str)) {
        write("Cancelled.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    pct = to_int(str);
    if(pct < 1 || pct > 98) {
        write("Percentage must be 1-98.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    sscanf(pending_action, "grant_language:%s", lang_name);
    if(!lang_name || !sizeof(lang_name)) {
        write("Error: no language selected.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    /* rpgrant-20261125: grant_language() never lowers a language; say so. */
    have = (int)((mapping)LANGUAGE_D->query_known(selected_player))[lang_name];
    if(have >= pct) {
        write((string)selected_player->query_cap_name() + " already knows " + lang_name +
              " at " + have + "%. Nothing was changed.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    LANGUAGE_D->grant_language(selected_player, lang_name, pct);
    write("Granted " + lang_name + " at " + pct + "% to " +
          (string)selected_player->query_cap_name() + ".\n");
    tell_object(selected_player,
        "An RP wizard has granted you the language: " + lang_name +
        " (" + pct + "%)\n");

    catch(log_file("rp_wizard/skills",
        (string)this_player()->query_name() + " granted language '" + lang_name +
        "' at " + pct + "% to " + (string)selected_player->query_name() +
        ": " + ctime(time()) + "\n"));

    show_menu();
    input_to("handle_choice");
}

// ── Option 6: Remove a language ──────────────────────────────────────────────

void do_remove_language_entry() {
    mapping langs;
    string *lang_keys;
    int i, pct;

    if(!selected_player || !objectp(selected_player)) {
        write("No player selected. Use option 1 first.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    langs = (mapping)LANGUAGE_D->query_known(selected_player);
    lang_keys = keys(langs);

    if(!sizeof(lang_keys)) {
        write((string)selected_player->query_cap_name() + " knows no languages.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    skill_page = lang_keys;
    skill_page_num = 0;

    write("Current languages for " + (string)selected_player->query_cap_name() + ":");
    for(i = 0; i < sizeof(lang_keys); i++) {
        pct = langs[lang_keys[i]];
        if(pct >= 98)
            write(sprintf(" %2d. %-30s 98%% [native]", i + 1, lang_keys[i]));
        else
            write(sprintf(" %2d. %-30s %d%%", i + 1, lang_keys[i], pct));
    }
    write("Remove which language (number/name): ");
    input_to("pick_remove_language");
}

void pick_remove_language(string str) {
    int choice;
    string lang_name;
    mapping langs;
    string *ks;
    string *parts;
    string new_env;
    int pct;
    int i;

    if(!tool_auth_ok()) return;
    if(!target_ok()) return;
    if(!str || !sizeof(str)) {
        write("Cancelled.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    choice = to_int(str);
    if(choice >= 1 && choice <= sizeof(skill_page))
        lang_name = skill_page[choice - 1];
    else
        lang_name = capitalize(lower_case(str));

    if(!lang_name || !sizeof(lang_name)) {
        write("Invalid.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    langs = (mapping)LANGUAGE_D->query_known(selected_player);
    pct = langs[lang_name];
    if(pct >= 98) {
        write("Cannot remove " + lang_name + " -- it is a native language.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    ks = keys(langs);
    parts = ({});
    for(i = 0; i < sizeof(ks); i++) {
        if(ks[i] == lang_name) continue;
        parts += ({ ks[i] + ":" + langs[ks[i]] });
    }
    new_env = implode(parts, ",");
    selected_player->setenv("rifts_languages", new_env);

    write("Removed " + lang_name + " from " +
          (string)selected_player->query_cap_name() + ".\n");
    tell_object(selected_player,
        "An RP wizard has removed: " + lang_name + "\n");

    catch(log_file("rp_wizard/skills",
        (string)this_player()->query_name() + " removed language '" + lang_name +
        "' from " + (string)selected_player->query_name() +
        ": " + ctime(time()) + "\n"));

    show_menu();
    input_to("handle_choice");
}

// ── Option 7: View skill request queue ───────────────────────────────────────

void do_view_queue() {
    mapping all_reqs;
    string *pnames;
    mapping req;
    int i, age_mins;

    all_reqs = (mapping)SKILL_REQUEST_D->get_all_requests();
    pnames = keys(all_reqs);

    if(!sizeof(pnames)) {
        write("No pending skill requests.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    skill_page = pnames;
    skill_page_num = 0;

    write("=== Pending Skill Requests ===");
    for(i = 0; i < sizeof(pnames); i++) {
        req = all_reqs[pnames[i]];
        age_mins = (time() - (int)req["time"]) / 60;
        write(sprintf(" %d. %s requests: %s",
            i + 1,
            (string)req["cap_name"],
            (string)req["text"]));
        write(sprintf(" Submitted: %d minute%s ago",
            age_mins, (age_mins == 1 ? "" : "s")));
    }
    write("\nType request number to load player, or 0 to return: ");
    pending_action = "queue_select";
    input_to("queue_pick");
}

void queue_pick(string str) {
    int choice;
    string pname;
    object ob;
    mapping req;

    if(!tool_auth_ok()) return;
    if(!str || str == "0") {
        show_menu();
        input_to("handle_choice");
        return;
    }
    choice = to_int(str);
    if(choice < 1 || choice > sizeof(skill_page)) {
        write("Invalid.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }

    pname = skill_page[choice - 1];
    req = (mapping)SKILL_REQUEST_D->get_request(pname);
    ob = find_player(pname);

    if(ob) {
        selected_player = ob;
        write("Selected: " + (string)ob->query_cap_name() + "\n");
    } else {
        write("Note: " + capitalize(pname) + " is not currently online.\n");
    }

    if(req)
        write("Their request: " + (string)req["text"] + "\n");

    SKILL_REQUEST_D->clear_request(pname);
    write("Request cleared from queue.\n");
    show_menu();
    input_to("handle_choice");
}

/* ── Option 8: Assign an OCC (occ-assign-20261121) ──────────────────────────
   One OCC per character, given after creation. Eligibility, the one-OCC
   rule and the grants are all in RIFTS_START_D->assign_occ(); this menu
   only lists, asks and confirms. */

void do_assign_occ_entry() {
    string *ok;
    string cur;

    if(!selected_player || !objectp(selected_player)) {
        write("No player selected. Use option 1 first.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    if(!target_ok()) { show_menu(); input_to("handle_choice"); return; }
    cur = (string)selected_player->getenv("rifts_occ");
    write("\n" + (string)selected_player->query_cap_name() + ": " +
        capitalize((string)selected_player->query_race() || "unknown") +
        ", OCC: " + ((cur && sizeof(cur)) ? capitalize(cur) : "none"));
    ok = (string *)OCC_D->query_assignable_occs(selected_player);
    if(!sizeof(ok)) {
        write("No OCC can be assigned to this character now.");
        if(sizeof(OCC_D->query_occs()))
            write((string)OCC_D->query_assign_refusal(
                ((string *)OCC_D->query_occs())[0], selected_player));
        show_menu();
        input_to("handle_choice");
        return;
    }
    write("Eligible now: " + implode(map(ok, (: capitalize($1) :)), ", "));
    write("OCC to assign (blank cancels): ");
    input_to("assign_occ_name");
}

void assign_occ_name(string str) {
    string why;

    if(!tool_auth_ok()) return;
    if(!str || !sizeof(str)) {
        write("Cancelled.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    if(!target_ok()) { show_menu(); input_to("handle_choice"); return; }
    str = lower_case(str);
    why = (string)OCC_D->query_assign_refusal(str, selected_player);
    if(why) {
        write(why + "\nNothing was changed.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    pending_action = "assign_occ:" + str;
    write("Assign the " + capitalize(str) + " OCC to " +
        (string)selected_player->query_cap_name() +
        "? It cannot be replaced afterwards. (y/n): ");
    input_to("assign_occ_confirm");
}

void assign_occ_confirm(string str) {
    string occ;
    mapping res;
    string *lines;
    int i;

    if(!tool_auth_ok()) return;
    occ = 0;
    if(pending_action) sscanf(pending_action, "assign_occ:%s", occ);
    pending_action = "";
    if(!str || lower_case(str) != "y" || !occ) {
        write("Cancelled. Nothing was changed.\n");
        show_menu();
        input_to("handle_choice");
        return;
    }
    if(!target_ok()) { show_menu(); input_to("handle_choice"); return; }
    res = (mapping)RIFTS_START_D->assign_occ(selected_player, occ);
    lines = (string *)res["lines"];
    for(i = 0; i < sizeof(lines); i++) write(lines[i]);
    if(res["ok"])
        tell_object(selected_player, "An RP wizard has given you the " +
            capitalize(occ) + " OCC.\n" +
            implode((string *)res["player"], "\n") + "\n");
    show_menu();
    input_to("handle_choice");
}

/* rpgrant-20261125: the daemon's spelling of a language name, or 0. */
private string canonical_language(string str) {
    string *all;
    int i;

    if(!str || !sizeof(str)) return 0;
    all = (string *)LANGUAGE_D->query_all_languages();
    for(i = 0; i < sizeof(all); i++)
        if(lower_case(all[i]) == lower_case(str)) return all[i];
    return 0;
}
