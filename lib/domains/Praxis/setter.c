// /d/Praxis/setter.c
// Character creation room - race and OCC selection for AetherMUD
// Based on the Nightmare Mudlib setter by Shadowwolf@Nightmare (July 1992)
// Modified by Descartes of Borg for the race daemon (10 June 1993)
// Extended for Palladium Rifts attributes and OCC selection

#include <std.h>
#include <rooms.h>
#include <daemons.h>

/* Legacy NM3 fantasy races retired from mortal chargen. Creators can   */
/* still pick them for testing. Rifts-legal species that also exist in  */
/* RACE_D (dwarf, elf, human, ogre, orc, atlantean) stay available      */
/* through the Rifts race list.                                         */
#define RETIRED_LEGACY_RACES ({ "artrell", "faerie", "giant", "gnome", \
    "half-elf", "halfling", "half-orc", "hobbit", "kender", "klingon", \
    "nymph", "satyr" })

/* racehide-20261124 (owner decision): Rifts races not open to NEW
   characters until sourced descriptions exist. Hidden from the list and
   refused here for everyone (no creator exemption). The race definitions
   in RIFTS_D stay; characters that already have one keep it. */
#define UNOPENED_RACES ({ "brodkil", "dragon hatchling", "kittani", \
    "lyn-srial", "simvan", "wolfen" })

inherit ROOM;

int start_cmd(string str);
void do_rolls();
void do_alignment_start();
void do_region_start();
void finish_creation();
void do_elective_skills_start();
void do_wp_choice_start();
int do_wp_choice_pick(string str);
private void show_wp_choice_prompt();
private void show_skill_menu();
private int skill_number(int n);
private int wp_number(int n);
int do_elective_skill_pick(string str);
void do_secondary_skills_start();
int do_secondary_skill_pick(string str);
void begin_creation();
void begin_creation_state();
void resume_creation();
void creation_prompt(string step);
void apply_race_body_pools(string race);
void apply_rifts_race_attributes(string race);
private void show_race_list();
private void arrival_guidance(object player, string region);
private int race_first();
private int original_order();
private int original_step(string step, int n, string str);
private void show_original_roll(int just_rolled);
void do_original_roll();
private string race_refusal(string str);
private void commit_race(string str);
void do_race_roll();
private void show_current_roll();
private int pick_stats_first(string str);
private int number_step(string str);
private int migrate_to_original();
private string *numbered_races();
private int menu_number(string str);
private void show_roll_menu(int left, int just_rolled);
private void show_alignment_list();
private string alignment_name(int choice);
private int commit_alignment(int choice);

/* Requested flow (docs/plans/account-character-creation-request.md):
   one initial roll plus five rerolls, the last result is kept; Americas
   starts in Chi-Town; the OCC is granted later by an RP-Wizard, not chosen
   here. (accounts-20261121)
   Owner decision 2026-11-21 (chargen-race-first-20261121): region, then
   race/RCC (pick, then confirm; fixed after that), then the attributes are
   rolled with that race's own dice (RIFTS_D->do_rifts_rolls): one initial
   roll plus five rerolls, "pick keep" keeps the last displayed roll. New
   creations carry chargen_order "race_first". A character saved part-way
   through the earlier order (3d6 rolled, no race yet) keeps that earlier
   behavior; one that chose a region but rolled nothing moves to race first
   (nothing is lost).
   chargenui-20261125 (owner decision 2026-11-25): one command style for
   zone, race, attributes and alignment: choose <number> (race also takes
   choose <race name>), with explicit confirm/back menus and a safe cancel.
   The older commands stay as aliases with their old behavior: pick <race>
   (twice to confirm), pick roll, pick reroll, pick keep, region <name>,
   alignment <N> (commits at once). The race list is numbered in
   alphabetical order for display only; the registry order in RIFTS_D is
   not changed. Cancel at the roll step never returns to race selection
   and never resets the roll counter.
   chargenorder-20261207 (owner 2026-12-07): numbers only. Every creation menu
   is a numbered list ending "Enter a number:" (the reroll menu "1 to reroll,
   2 to keep:") and a bare number commits at once. choose, cancel, region,
   start, alignment and gender are no longer commands here; pick is kept only
   for the named W.P. and skill steps after alignment. back stays. */
#define MAX_ROLLS      6
#define ORIGINAL_ROLLS 5   /* chargenorder-20261207: the original order's rolls */
#define CHITOWN_START  "/domains/chitown/areas/chitown_gate"
/* Americas arrival for Coalition enemies: the gate guards attack them, so
   they arrive among the refugee tents of the Chi-Town Burbs (no hostile
   spawns there). */
#define CHITOWN_BURBS_START "/domains/chitown/areas/burb_refugee_camp"

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 1);
    set_long(
        "You exist in a void between possibilities. Reality waits for you "
        "to decide what you will become. The Rifts have torn the world "
        "apart. Who will you be in what remains?\n\n"
        "Character creation walks you through five steps, one at a "
        "time: starting zone, attribute roll, gender, race and alignment.");
    set_items(
        (["room" : "The void from which all characters are born.",
          "list" : "A list of playable races in AetherMUD."]) );
}

void init() {
    string step;

    ::init();
    add_action("read", "read");
    add_action("list_cmd", "list");
    add_action("number_cmd", "", 1);
    add_action("back_cmd", "back");
    if(!interactive(this_player())) return;
    /* Staff skip creation, except a staff character with no race: the first
       admin made by the login.cnf installer starts with no race or stats. */
    if(creatorp(this_player()) && this_player()->query_race()) return;
    step = (string)this_player()->getenv("creation_step");
    if(this_player()->query_race() && (!step || step == "" || step == "done"))
        return;
    /* chargenorder-20261207: no prompt here. A character arrives only at login (std/user.c setup moves it
       here before the news); daemon/news.c end_news() then shows the room and the step once, after the news.
       Before, this printed the step and end_news printed it again after a news page (chargenshow-20261130),
       so a new character saw the zone menu twice. */
    if(!step || step == "" || (step == "done" && !this_player()->query_race()))
        begin_creation_state();
}

/* The state of a new creation, without the prompt (see init()). */
void begin_creation_state() {
    this_player()->setenv("creation_step", "region");
    this_player()->set_rolls(0);
    this_player()->remove_env("stats_rolled");
    this_player()->remove_env("awaiting_occ");
    this_player()->remove_env("awaiting_alignment");
    this_player()->remove_env("awaiting_region");
    this_player()->remove_env("awaiting_elective_skills");
    this_player()->remove_env("awaiting_secondary_skills");
    this_player()->remove_env("secondary_picks_remaining");
    this_player()->remove_env("awaiting_wp_choice");
    this_player()->remove_env("wp_choice_ancient");
    this_player()->remove_env("wp_choice_modern");
    this_player()->remove_env("pending_race");
    this_player()->remove_env("pending_alignment");
    this_player()->remove_env("skill_menu_cat");
}

void begin_creation() {
    begin_creation_state();
    creation_prompt("region");
}

void creation_prompt(string step) {
    if(original_order()) {
        if(step == "stats") {
            write("\n=== STEP 2: ROLL YOUR ATTRIBUTES ===");
            write("Each attribute is rolled with 3d6. You have " + ORIGINAL_ROLLS + " rolls in all; "
                  "the last roll is kept. Your race adjusts the kept roll at step 4.");
            if((int)this_player()->query_rolls() < 1) {
                write("  1. Roll");
                write("Type back to return to the previous step.");
                write("Enter a number:");
            } else
                show_original_roll(0);
            return;
        }
        if(step == "gender") {
            write("\n=== STEP 3: MALE OR FEMALE ===");
            write("  1. Male");
            write("  2. Female");
            write("Type back to return to the previous step.");
            write("Enter a number:");
            return;
        }
        if(step == "race") {
            write("\n=== STEP 4: RACE / RCC ===");
            write("The race you take adjusts your kept roll once.");
            show_race_list();
            return;
        }
    }
    if(step == "region") {
        write("\n=== STEP 1: STARTING ZONE ===");
        write("Where does your story begin on Rifts Earth?\n");
        write("  1. The Americas (Chi-Town)");
        write("  2. Europe (New Camelot)");
        write("  3. Atlantis (Splynn market shores)");
        write("Enter a number:");
        return;
    }
    /* An earlier race-first save with its race taken: the roll with the race's own dice. */
    if(step == "stats" && race_first()) {
        write("\n=== STEP 3: ROLL ATTRIBUTES ===");
        if((int)this_player()->query_rolls() < 1) {
            write("Your attributes are rolled with your race's own dice.");
            write("  1. Roll");
            write("Enter a number:");
        } else
            show_current_roll();
        return;
    }
    if(step == "alignment") {
        do_alignment_start();
        return;
    }
}

void resume_creation() {
    string step;

    step = (string)this_player()->getenv("creation_step");
    if(!step || step == "" || step == "done") {
        if(!this_player()->query_race())
            begin_creation();
        return;
    }
    write("\nWelcome back. You are still creating your character.\n");
    if(step == "region" || (string)this_player()->getenv("awaiting_region") == "1") {
        this_player()->setenv("creation_step", "region");
        creation_prompt("region");
        return;
    }
    if(migrate_to_original()) return;
    if(original_order() && (step == "stats" || step == "gender" || step == "race")) {
        creation_prompt(step);
        return;
    }
    if(race_first() && step == "stats") {
        write("Your race: " + capitalize((string)this_player()->query_race()) + ".");
        creation_prompt("stats");
        return;
    }
    if(step == "alignment" || (string)this_player()->getenv("awaiting_alignment") == "1") {
        this_player()->setenv("creation_step", "alignment");
        this_player()->remove_env("pending_alignment");
        creation_prompt("alignment");
        return;
    }
    /* nogm-20261207: there is no OCC step (owner 2026-12-07). A character saved at the old step
       moves on: OCC none, then the skill steps (none without an OCC) and the end of creation. */
    if(step == "occ" || (string)this_player()->getenv("awaiting_occ") == "1") {
        this_player()->remove_env("awaiting_occ");
        if(!(string)this_player()->getenv("rifts_occ"))
            this_player()->setenv("rifts_occ", "none");
        do_elective_skills_start();
        return;
    }
    if(step == "wp" || (string)this_player()->getenv("awaiting_wp_choice") == "1") {
        show_wp_choice_prompt();
        return;
    }
    if((string)this_player()->getenv("awaiting_elective_skills") == "1" ||
       (string)this_player()->getenv("awaiting_secondary_skills") == "1") {
        show_skill_menu();
        return;
    }
    begin_creation();
}

private int roll_d6(int count) {
    int total;
    int i;

    total = 0;
    for(i = 0; i < count; i++)
        total += random(6) + 1;
    return total;
}

void apply_race_body_pools(string race) {
    object player;
    int pe, hp, sdc, mdc;
    string *rflags;

    player = this_player();
    if(!race || !sizeof(race)) return;
    pe = (int)player->query_stats("PE");
    if((int)RIFTS_D->is_mdc_race(race)) {
        mdc = (int)RIFTS_D->init_mdc(race, pe);
        player->set_stats("MDC", mdc);
        player->set_stats("max_MDC", mdc);
        sdc = pe * 2;
        /* guide1-20261201 (reference guide, S.D.C.): dragons do not get physical S.D.C. */
        if(strsrch(lower_case(race), "dragon") != -1) sdc = 0;
        player->set_stats("SDC", sdc);
        player->set_stats("max_SDC", sdc);
        player->set_stats("is_MDC", 1);
        player->set_property("rifts_mdc_race", 1);
        player->setenv("rifts_mdc_race", "1");
        hp = (int)RIFTS_D->init_hp(race, pe);
        player->set_stats("rifts_hp", hp);
        player->set_stats("max_rifts_hp", hp);
        write(sprintf(" Body pools: HP %d, MDC %d", hp, mdc));
    } else {
        sdc = (int)RIFTS_D->init_sdc(race, pe);
        player->set_stats("SDC", sdc);
        player->set_stats("max_SDC", sdc);
        player->set_stats("MDC", 0);
        player->set_stats("max_MDC", 0);
        player->set_stats("is_MDC", 0);
        hp = (int)RIFTS_D->init_hp(race, pe);
        player->set_stats("rifts_hp", hp);
        player->set_stats("max_rifts_hp", hp);
        write(sprintf(" Body pools: HP %d, SDC %d", hp, sdc));
    }
    rflags = (string *)RIFTS_D->query_race_flags(race);
    player->setenv("rifts_flags", implode(rflags, ","));
}

/* Apply race-specific Palladium dice after the player picks a race.
 * The earlier "pick roll" is a plain 3d6 preview only. Without this,
 * RCC-only races (dragons, vampires, etc.) kept human-scale attributes
 * forever because they never hit OCC-step pick reroll / do_rolls(). */
void apply_rifts_race_attributes(string race) {
    mapping borg;
    string *keys_arr;
    string *rflags;
    int i, tmp, sdc, mdc, hp;

    if(!race || !sizeof(race)) return;
    if(!(int)RIFTS_D->is_rifts_race(race)) return;

    borg = (mapping)RIFTS_D->do_rifts_rolls(race);
    keys_arr = keys(borg);
    for(i = 0, tmp = sizeof(keys_arr); i < tmp; i++)
        this_player()->set_stats(keys_arr[i], borg[keys_arr[i]]);

    if((int)RIFTS_D->is_mdc_race(race)) {
        mdc = (int)RIFTS_D->init_mdc(race, borg["PE"]);
        this_player()->set_stats("MDC", mdc);
        this_player()->set_stats("max_MDC", mdc);
        sdc = (int)borg["PE"] * 2;
        /* guide1-20261201 (reference guide, S.D.C.): dragons do not get physical S.D.C. */
        if(strsrch(lower_case(race), "dragon") != -1) sdc = 0;
        this_player()->set_stats("SDC", sdc);
        this_player()->set_stats("max_SDC", sdc);
        this_player()->set_stats("is_MDC", 1);
        this_player()->set_property("rifts_mdc_race", 1);
        this_player()->setenv("rifts_mdc_race", "1");
    } else {
        sdc = (int)RIFTS_D->init_sdc(race, borg["PE"]);
        this_player()->set_stats("SDC", sdc);
        this_player()->set_stats("max_SDC", sdc);
        this_player()->set_stats("MDC", 0);
        this_player()->set_stats("max_MDC", 0);
        this_player()->set_stats("is_MDC", 0);
        this_player()->remove_property("rifts_mdc_race");
        this_player()->remove_env("rifts_mdc_race");
    }

    hp = (int)RIFTS_D->init_hp(race, borg["PE"]);
    this_player()->set_stats("rifts_hp", hp);
    this_player()->set_stats("max_rifts_hp", hp);

    rflags = (string *)RIFTS_D->query_race_flags(race);
    this_player()->setenv("rifts_flags", implode(rflags, ","));

    if((int)RIFTS_D->is_mdc_race(race)) {
        write(sprintf(
            " IQ:%-3d ME:%-3d MA:%-3d PS:%-3d\n"
            " PP:%-3d PE:%-3d PB:%-3d Spd:%-3d\n"
            " HP: %d MDC: %d",
            borg["IQ"], borg["ME"], borg["MA"], borg["PS"],
            borg["PP"], borg["PE"], borg["PB"], borg["Spd"],
            hp, mdc));
    } else {
        write(sprintf(
            " IQ:%-3d ME:%-3d MA:%-3d PS:%-3d\n"
            " PP:%-3d PE:%-3d PB:%-3d Spd:%-3d\n"
            " HP: %d SDC: %d",
            borg["IQ"], borg["ME"], borg["MA"], borg["PS"],
            borg["PP"], borg["PE"], borg["PB"], borg["Spd"],
            hp, sdc));
    }
}

// ── list (race list) ─────────────────────────────────────────────────────
/* nogm-20261207: 'list' shows the race list during the race step. Creation has no OCC step
   (owner 2026-12-07); OCCs are granted in play by staff (occ.assign). */
int list_cmd(string str) {
    if((string)this_player()->getenv("creation_step") == "race") {
        show_race_list();
        return 1;
    }
    notify_fail("Type list during race selection to see the races.\n");
    return 0;
}

// ── Race selection ──────────────────────────────────────────────────────────

/* ── Race first, then racial dice (chargen-race-first-20261121) ──────────── */

private int race_first() {
    return (string)this_player()->getenv("chargen_order") == "race_first";
}

/* The same race checks the creation step always had. 0 = allowed. */
private string race_refusal(string str) {
    if(!str || !sizeof(str)) return "Enter a number from the list.";
    if(member_array(lower_case(str), UNOPENED_RACES) != -1)
        return capitalize(lower_case(str)) + " is not open for new characters yet.\n"
               "Enter a number from the list.";
    if(str == "satyr" && (string)this_player()->query_gender() != "male")
        return "You must be male to be a satyr.\nEnter another number.";
    if(str == "nymph" && (string)this_player()->query_gender() != "female")
        return "You must be female to be a nymph.\nEnter another number.";
    if((int)RIFTS_D->is_admin_race(str) && !creatorp(this_player()))
        return "That is not a valid race.\nEnter a number from the list.";
    if(member_array(str, RETIRED_LEGACY_RACES) != -1 && !creatorp(this_player()))
        return "That is not a valid race.\nEnter a number from the list.";
    if(member_array(str, (string *)RACE_D->query_races()) == -1 &&
       !RIFTS_D->is_rifts_race(str))
        return "That is not a valid race.\nEnter a number from the list.";
    return 0;
}

/* Race, body and the once-only race settings. Attributes are not touched. */
private void commit_race(string str) {
    this_player()->set_race(str);
    this_player()->new_body();
    this_player()->set_class("child");
    if((string)this_player()->query_gender() == "male")
        this_player()->setenv("TITLE", "Newbie $N the boy");
    else
        this_player()->setenv("TITLE", "Newbie $N the girl");
    this_player()->init_skills("child");
    if(str == "secondary vampire" || str == "wild vampire")
        this_player()->set_property("visible_race", "human");
}

private int pick_stats_first(string str) {
    if(str == "roll" || str == "reroll") {
        do_race_roll();
        return 1;
    }
    if(str == "keep") {
        if((int)this_player()->query_rolls() < 1) {
            write("You have not rolled yet. Enter 1 to roll.");
            return 1;
        }
        write("You keep this roll.");
        this_player()->setenv("creation_step", "alignment");
        do_alignment_start();
        return 1;
    }
    write("Your race is " + capitalize((string)this_player()->query_race()) +
          " and can no longer be changed.");
    if((int)this_player()->query_rolls() < 1)
        write("Enter 1 to roll.");
    else
        show_current_roll();
    return 1;
}

/* One roll with the confirmed race's own dice. Never more than MAX_ROLLS. */
void do_race_roll() {
    object player;
    string race;
    int rolls, left, i;
    string *keys_arr;

    player = this_player();
    rolls = (int)player->query_rolls();
    race = (string)player->query_race();
    if(rolls >= MAX_ROLLS) {
        write("No rerolls remain. Your current roll is unchanged.");
        show_current_roll();
        return;
    }
    if(rolls == 0)
        write("\nYour initial roll (" + race + " dice):");
    else
        write("\nReroll " + rolls + " of 5 (" + race + " dice):");
    if((int)RIFTS_D->is_rifts_race(race)) {
        apply_rifts_race_attributes(race);
    } else {
        /* Legacy NM3 races (creator testing): plain 3d6, their own pools. */
        keys_arr = ({ "IQ", "ME", "MA", "PS", "PP", "PE", "PB", "Spd" });
        for(i = 0; i < sizeof(keys_arr); i++)
            player->set_stats(keys_arr[i], roll_d6(3));
        player->set_stats("strength", (int)player->query_stats("PS"));
        player->set_stats("constitution", (int)player->query_stats("PE"));
        player->set_stats("intelligence", (int)player->query_stats("IQ"));
        player->set_stats("wisdom", (int)player->query_stats("ME"));
        player->set_stats("dexterity", (int)player->query_stats("PP"));
        player->set_stats("charisma", (int)player->query_stats("PB"));
        write(sprintf(" IQ:%-3d ME:%-3d MA:%-3d PS:%-3d\n PP:%-3d PE:%-3d PB:%-3d Spd:%-3d",
            (int)player->query_stats("IQ"), (int)player->query_stats("ME"),
            (int)player->query_stats("MA"), (int)player->query_stats("PS"),
            (int)player->query_stats("PP"), (int)player->query_stats("PE"),
            (int)player->query_stats("PB"), (int)player->query_stats("Spd")));
        apply_race_body_pools(race);
    }
    player->set_rolls(rolls + 1);
    player->setenv("stats_rolled", "1");
    left = MAX_ROLLS - 1 - rolls;
    show_roll_menu(left, 1);
}

/* Shows the current (kept) roll without rolling. */
private void show_current_roll() {
    object p;
    int left;

    p = this_player();
    write(sprintf(" IQ:%-3d ME:%-3d MA:%-3d PS:%-3d\n PP:%-3d PE:%-3d PB:%-3d Spd:%-3d",
        (int)p->query_stats("IQ"), (int)p->query_stats("ME"),
        (int)p->query_stats("MA"), (int)p->query_stats("PS"),
        (int)p->query_stats("PP"), (int)p->query_stats("PE"),
        (int)p->query_stats("PB"), (int)p->query_stats("Spd")));
    if((int)p->query_stats("is_MDC"))
        write(sprintf(" HP: %d MDC: %d", (int)p->query_stats("max_rifts_hp"),
            (int)p->query_stats("max_MDC")));
    else
        write(sprintf(" HP: %d SDC: %d", (int)p->query_stats("max_rifts_hp"),
            (int)p->query_stats("max_SDC")));
    left = MAX_ROLLS - (int)p->query_rolls();
    show_roll_menu(left, 0);
}

// ── Alignment selection ────────────────────────────────────────────────────
//
// Presented to Rifts characters after race and OCC are finalized.
// Numeric alignment stored in Nightmare's standard -1500..1500 range;
// Palladium name stored in "rifts_alignment" env var.

void do_alignment_start() {
    if(!(int)RIFTS_D->is_rifts_race((string)this_player()->query_race())) {
        finish_creation();
        return;
    }
    this_player()->setenv("awaiting_alignment", "1");
    this_player()->setenv("creation_step", "alignment");
    this_player()->remove_env("pending_alignment");
    show_alignment_list();
}

private void show_alignment_list() {
    write(original_order() ? "\n=== STEP 5: ALIGNMENT ===" : "\n=== STEP 4: ALIGNMENT ===");
    write("1. Principled Honest, law-abiding hero");
    write("2. Scrupulous Good but bends rules for the greater good");
    write("3. Unprincipled Selfish but not evil, values freedom");
    write("4. Anarchist No rules, but not necessarily cruel");
    write("5. Miscreant Self-serving, uses others without remorse");
    write("6. Aberrant Evil but bound by a personal code of honor");
    write("7. Diabolic Pure evil, no remorse, no limits");
    write("");
    if(race_first()) write("Type back to return to the previous step.");
    write("Enter a number:");
}

private string alignment_name(int choice) {
    switch(choice) {
        case 1: return "Principled";
        case 2: return "Scrupulous";
        case 3: return "Unprincipled";
        case 4: return "Anarchist";
        case 5: return "Miscreant";
        case 6: return "Aberrant";
        case 7: return "Diabolic";
    }
    return 0;
}

/* Players have no set_alignment() (only std/monster.c defines it; the call
   on a user did nothing, so every new character kept alignment 0). The
   player API is add_alignment(), clamped to +/-40 per call, so step to the
   exact value. Bounded: at most 76 steps across the -1500..1500 range. */
private void set_creation_alignment(object player, int target) {
    int diff, step, guard;

    guard = 0;
    while((diff = target - (int)player->query_alignment()) != 0 && guard++ < 80) {
        step = diff;
        if(step > 40) step = 40;
        if(step < -40) step = -40;
        player->add_alignment(step);
    }
}

/* The alignment effects are exactly the earlier alignment_cmd body. */
private int commit_alignment(int choice) {
    int al_val;
    string al_name;

    switch(choice) {
    case 1: al_name = "Principled"; al_val = 900; break;
    case 2: al_name = "Scrupulous"; al_val = 600; break;
    case 3: al_name = "Unprincipled"; al_val = 200; break;
    case 4: al_name = "Anarchist"; al_val = -100; break;
    case 5: al_name = "Miscreant"; al_val = -500; break;
    case 6: al_name = "Aberrant"; al_val = -900; break;
    case 7: al_name = "Diabolic"; al_val = -1200; break;
    default:
        write("Enter a number from 1 to 7.");
        return 1;
    }
    this_player()->remove_env("awaiting_alignment");
    set_creation_alignment(this_player(), al_val);
    this_player()->setenv("rifts_alignment", al_name);
    write("\nAlignment chosen: " + al_name);

    {
        string race;
        race = lower_case((string)this_player()->query_race());
        if(race == "dog boy") {
            string *occ_flags;
            this_player()->setenv("dog_boy", "1");
            this_player()->setenv("rifts_occ", "coalition soldier");
            this_player()->set_class("coalition soldier");
            occ_flags = ({ "military", "coalition" });
            this_player()->setenv("rifts_occ_flags", implode(occ_flags, ","));
            write("Dog Boys serve the Coalition States as military scouts.\n"
                  "You have been assigned the Coalition Soldier role.");
            do_elective_skills_start();
            return 1;
        }
        if(race == "cs psi-stalker" || race == "wild psi-stalker")
            this_player()->setenv("rifts_occ", "none");
    }

    /* No OCC step: where the Race/RCC allows one, an RP-Wizard grants it
       in play (requested flow, step 10). */
    this_player()->setenv("rifts_occ", "none");
    if((int)RIFTS_D->is_rifts_race((string)this_player()->query_race()) &&
       (int)OCC_D->query_occ_eligible((string)this_player()->query_race()))
        write("Your Race/RCC may take an Occupational Character Class later. "
              "Ask an RP-Wizard in play.");
    do_elective_skills_start();
    return 1;
}

// ── Attribute rolling ───────────────────────────────────────────────────────

void do_rolls() {
    mapping borg;
    string race;
    int i, tmp;
    string *keys_arr;

    if((int)this_player()->query_rolls() >= 5) {
        write("You can roll your stats no more.");
        return;
    }
    write("\nYou roll your attributes.");
    race = (string)this_player()->query_race();

    if((int)RIFTS_D->is_rifts_race(race)) {
        apply_rifts_race_attributes(race);
    }
    else {
        keys_arr = keys(borg = (mapping)RACE_D->do_rolls(race));
        for(i=0, tmp=sizeof(keys_arr); i<tmp; i++)
            this_player()->set_stats(keys_arr[i], borg[keys_arr[i]]);
    }
    this_player()->set_rolls(this_player()->query_rolls() + 1);
}

// ── Region selection ────────────────────────────────────────────────────────

void do_region_start() {
    creation_prompt("region");
}

/* The zone menu's numbers call start_cmd(); it is no longer a command (numbers only). */
int start_cmd(string str) {
    string region;
    string dest_room;

    if((string)this_player()->getenv("creation_step") != "region" &&
       (string)this_player()->getenv("awaiting_region") != "1")
        return 0;
    if(!str || !strlen(str)) {
        write("Enter a number from 1 to 3.");
        return 1;
    }
    str = lower_case(str);
    if(str == "americas" || str == "chitown") {
        region = "americas";
        dest_room = CHITOWN_START;
        write("The Americas. You will begin at the main gate of Chi-Town.");
    } else if(str == "atlantis" || str == "splynn") {
        region = "atlantis";
        dest_room = "/domains/Praxis/areas/splynn/splynn_entry";
        if(file_size(dest_room + ".c") <= 0)
            dest_room = "/domains/Praxis/rifts_welcome";
        write("Atlantis. The alien shores of Splynn await.");
    } else if(str == "europe" || str == "camelot") {
        region = "europe";
        dest_room = "/domains/newcamelot/areas/camelot_gate";
        if(file_size(dest_room + ".c") <= 0)
            dest_room = "/domains/Praxis/rifts_welcome";
        write("Europe. New Camelot and the old world's magic await.");
    } else {
        write("Enter a number from 1 to 3.");
        return 1;
    }
    this_player()->remove_env("awaiting_region");
    this_player()->setenv("home_region", region);
    this_player()->setenv("rifts_region", region);
    this_player()->set_primary_start(dest_room);
    /* chargenorder-20261207 (owner 2026-12-07): the original order, zone then the roll. */
    this_player()->setenv("chargen_order", "original");
    this_player()->setenv("creation_step", "stats");
    this_player()->set_rolls(0);
    this_player()->remove_env("stats_rolled");
    this_player()->remove_env("pending_race");
    creation_prompt("stats");
    return 1;
}

// -- Weapon proficiency choices (OCC "W.P. Two Ancient" style grants) ------

/* Choices of one kind the player can still take (not already known). */
private string *wp_open_choices(string kind) {
    string *all, *out;
    int i;

    all = (string *)RIFTS_SKILLS_D->query_wp_choices(kind);
    out = ({});
    for(i = 0; i < sizeof(all); i++)
        if(!(int)RIFTS_COMBAT_D->query_has_wp(this_player(), all[i]))
            out += ({ all[i] });
    return out;
}

/* Remaining picks of a kind, capped at what is still open. */
private int wp_left(string kind) {
    int n;
    string *open;

    n = to_int((string)this_player()->getenv("wp_choice_" + kind));
    if(n <= 0) return 0;
    open = wp_open_choices(kind);
    if(n > sizeof(open)) n = sizeof(open);
    return n;
}

private void finish_wp_choice() {
    this_player()->remove_env("awaiting_wp_choice");
    this_player()->remove_env("wp_choice_ancient");
    this_player()->remove_env("wp_choice_modern");
    do_elective_skills_start();
}

/* chargenorder-20261207 (numbers only): the W.P. still open, ancient first, then modern, as one numbered list. */
private string *wp_menu() {
    string *out;
    int k;

    out = ({});
    for(k = 0; k < 2; k++)
        if(wp_left(k ? "modern" : "ancient") > 0)
            out += wp_open_choices(k ? "modern" : "ancient");
    return out;
}

private void show_wp_choice_prompt() {
    string *menu;
    int i;

    menu = wp_menu();
    write("\n=== WEAPON PROFICIENCIES ===");
    write("Your OCC grants weapon proficiencies (W.P.). A W.P. gives a bonus to strike with that kind of "
          "weapon (see help wp).");
    write("Ancient W.P. left: " + wp_left("ancient") + ". Modern W.P. left: " + wp_left("modern") + ".");
    for(i = 0; i < sizeof(menu); i++)
        write(sprintf("  %d. %s (%s)", i + 1, capitalize(menu[i][3..]),
              (string)RIFTS_SKILLS_D->query_wp_kind(menu[i])));
    write("Enter a number:");
}

private int wp_number(int n) {
    string *menu;

    menu = wp_menu();
    if(n < 1 || n > sizeof(menu)) {
        write("Enter a number from 1 to " + sizeof(menu) + ".");
        return 1;
    }
    return do_wp_choice_pick(menu[n - 1][3..]);
}

void do_wp_choice_start() {
    if(wp_left("ancient") + wp_left("modern") <= 0) {
        finish_wp_choice();
        return;
    }
    this_player()->setenv("awaiting_wp_choice", "1");
    this_player()->setenv("creation_step", "wp");
    show_wp_choice_prompt();
}

int do_wp_choice_pick(string str) {
    string key, kind;
    int n;

    if((string)this_player()->getenv("awaiting_wp_choice") != "1") return 0;
    if(!str || !strlen(str)) {
        show_wp_choice_prompt();
        return 1;
    }
    key = "wp " + lower_case(str);
    kind = (string)RIFTS_SKILLS_D->query_wp_kind(key);
    if(!kind) {
        write("'" + str + "' is not a W.P. you can take here.");
        show_wp_choice_prompt();
        return 1;
    }
    if((int)RIFTS_COMBAT_D->query_has_wp(this_player(), key)) {
        write("You already have " + (string)RIFTS_SKILLS_D->query_wp_title(key) + ".");
        return 1;
    }
    if(wp_left(kind) <= 0) {
        write("You have no " + kind + " W.P. picks left.");
        show_wp_choice_prompt();
        return 1;
    }
    RIFTS_SKILLS_D->grant_skill(this_player(), key, 0);
    n = to_int((string)this_player()->getenv("wp_choice_" + kind)) - 1;
    this_player()->setenv("wp_choice_" + kind, sprintf("%d", n));
    write("Weapon proficiency added: " + (string)RIFTS_SKILLS_D->query_wp_title(key));
    if(wp_left("ancient") + wp_left("modern") <= 0) {
        write("All weapon proficiencies taken.");
        finish_wp_choice();
        return 1;
    }
    show_wp_choice_prompt();
    return 1;
}

// ── Elective skill selection ────────────────────────────────────────────────

private int get_elective_count(string occ) {
    mapping occ_data;
    int picks;

    if(!occ || occ == "" || occ == "none") return 0;
    occ_data = (mapping)OCC_D->query_occ(lower_case(occ));
    if(!occ_data) return 0;
    picks = (int)occ_data["occ_skill_picks"];
    return picks > 0 ? picks : 0;
}

private string map_occ_pick_category(string occ_cat) {
    string c;

    if(!occ_cat || !sizeof(occ_cat)) return "";
    c = lower_case(occ_cat);
    if(c == "rogue") return "espionage";
    if(c == "w.p.") return "weapons";
    if(c == "wilderness") return "survival";
    if(c == "pilot related") return "pilot";
    if(c == "science") return "technical";
    return c;
}

private string normalize_skill_category(string skill_cat) {
    string c;

    if(!skill_cat || !sizeof(skill_cat)) return "";
    c = lower_case(skill_cat);
    if(c == "rogue") return "espionage";
    if(c == "science") return "technical";
    return c;
}

private string get_elective_cats(string occ) {
    mapping occ_data;
    string *cats;
    string *mapped;
    int i;

    if(!occ || occ == "" || occ == "none") return "";
    occ_data = (mapping)OCC_D->query_occ(lower_case(occ));
    if(!occ_data) return "";
    cats = (string *)occ_data["occ_skills"];
    if(!cats || !sizeof(cats)) return "any";
    mapped = ({});
    for(i = 0; i < sizeof(cats); i++)
        mapped += ({ map_occ_pick_category(cats[i]) });
    return implode(mapped, ",");
}

private int get_secondary_count(string occ) {
    mapping occ_data;
    int picks;

    if(!occ || occ == "" || occ == "none") return 0;
    occ_data = (mapping)OCC_D->query_occ(lower_case(occ));
    if(!occ_data) return 0;
    picks = (int)occ_data["secondary_skills"];
    return picks > 0 ? picks : 0;
}

/* chargenorder-20261207 (numbers only): elective and secondary skills are taken from numbered lists, first a
   category, then a skill in it. skill_menu_cat holds the category being shown. The checks are the ones
   do_elective_skill_pick() and do_secondary_skill_pick() make, so every listed skill can be taken. */
#define SKILL_CATS ({ "weapons", "pilot", "military", "espionage", "technical", "survival", "physical", "lore" })

private int skill_step_secondary() {
    return (string)this_player()->getenv("awaiting_secondary_skills") == "1";
}

private string skill_cats_allowed() {
    string cats;

    if(skill_step_secondary()) return "any";
    cats = (string)this_player()->getenv("elective_cats_allowed");
    return (cats && cats != "") ? cats : "any";
}

/* The skills of a category still open at this step, in the daemon's order. */
private string *skill_menu_skills(string cat) {
    string *all, *out;
    string cats;
    mapping sdata;
    int i;

    out = ({});
    all = (string *)RIFTS_SKILLS_D->query_skills_by_category(cat);
    if(!all) return out;
    cats = skill_cats_allowed();
    for(i = 0; i < sizeof(all); i++) {
        sdata = (mapping)RIFTS_SKILLS_D->query_rifts_skill(all[i]);
        if(!sdata) continue;
        if((int)this_player()->query_skill(all[i]) > 0 ||
           (int)RIFTS_SKILLS_D->holds_bonus_skill(this_player(), all[i]))
            continue;
        if(cats != "any" &&
           strsrch(lower_case(cats), normalize_skill_category((string)sdata["category"])) == -1)
            continue;
        out += ({ all[i] });
    }
    return out;
}

/* The categories with at least one skill still open at this step. */
private string *skill_menu_cats() {
    string *pool, *out;
    string cats;
    int i;

    cats = skill_cats_allowed();
    pool = (cats == "any") ? SKILL_CATS : explode(cats, ",");
    out = ({});
    for(i = 0; i < sizeof(pool); i++)
        if(member_array(pool[i], out) == -1 && sizeof(skill_menu_skills(pool[i])))
            out += ({ pool[i] });
    return out;
}

/* Numbered entries in as many columns as fit 78 characters, each column as wide as the longest entry. */
private string numbered_columns(string *items) {
    string line;
    int i, w, per;

    w = 0;
    for(i = 0; i < sizeof(items); i++)
        if(strlen(items[i]) > w) w = strlen(items[i]);
    per = 78 / (w + 6);
    if(per < 1) per = 1;
    line = "";
    for(i = 0; i < sizeof(items); i++) {
        line += sprintf("%2d. %-*s", i + 1, w + 1, items[i]);
        if(i % per == per - 1 || i == sizeof(items) - 1) line += "\n";
        else line += " ";
    }
    return line;
}

/* Nothing left to take at this step: it ends as if its picks were used. */
private void end_skill_step() {
    this_player()->remove_env("skill_menu_cat");
    if(skill_step_secondary()) {
        this_player()->remove_env("awaiting_secondary_skills");
        this_player()->remove_env("secondary_picks_remaining");
        finish_creation();
        return;
    }
    this_player()->remove_env("awaiting_elective_skills");
    this_player()->remove_env("elective_picks_remaining");
    this_player()->remove_env("elective_cats_allowed");
    do_secondary_skills_start();
}

private void show_skill_menu() {
    string *list, *labels;
    string cat, title;
    int i, left;

    if(skill_step_secondary()) {
        title = "SECONDARY SKILLS";
        left = to_int((string)this_player()->getenv("secondary_picks_remaining"));
    } else {
        title = "ELECTIVE SKILLS";
        left = to_int((string)this_player()->getenv("elective_picks_remaining"));
    }
    cat = (string)this_player()->getenv("skill_menu_cat");
    if(cat && cat != "") {
        list = skill_menu_skills(cat);
        if(sizeof(list)) {
            write("\n=== " + title + ": " + capitalize(cat) + " ===");
            write("Skill picks left: " + left + ".");
            labels = ({});
            for(i = 0; i < sizeof(list); i++) labels += ({ capitalize(list[i]) });
            message("Ninfo", numbered_columns(labels), this_player());
            write("Type back to return to the categories.");
            write("Enter a number:");
            return;
        }
        this_player()->remove_env("skill_menu_cat");
    }
    list = skill_menu_cats();
    if(!sizeof(list)) {
        write("No skills remain to take at this step.");
        end_skill_step();
        return;
    }
    write("\n=== " + title + " ===");
    write("Skill picks left: " + left + ". Take a category, then a skill in it.");
    for(i = 0; i < sizeof(list); i++)
        write(sprintf("  %d. %s", i + 1, capitalize(list[i])));
    write("Enter a number:");
}

private int skill_number(int n) {
    string *list;
    string cat;
    int secondary;

    secondary = skill_step_secondary();
    cat = (string)this_player()->getenv("skill_menu_cat");
    if(!cat || cat == "") {
        list = skill_menu_cats();
        if(n < 1 || n > sizeof(list)) {
            write("Enter a number from 1 to " + sizeof(list) + ".");
            return 1;
        }
        this_player()->setenv("skill_menu_cat", list[n - 1]);
        show_skill_menu();
        return 1;
    }
    list = skill_menu_skills(cat);
    if(n < 1 || n > sizeof(list)) {
        write("Enter a number from 1 to " + sizeof(list) + ".");
        return 1;
    }
    this_player()->remove_env("skill_menu_cat");
    if(secondary) do_secondary_skill_pick(list[n - 1]);
    else do_elective_skill_pick(list[n - 1]);
    if((string)this_player()->getenv(secondary ? "awaiting_secondary_skills" : "awaiting_elective_skills") == "1")
        show_skill_menu();
    return 1;
}

void do_elective_skills_start() {
    string occ;
    int count;
    string cats;

    occ = lower_case((string)this_player()->getenv("rifts_occ"));
    if(!occ) occ = "none";
    count = get_elective_count(occ);
    if(count <= 0) {
        do_secondary_skills_start();
        return;
    }
    cats = get_elective_cats(occ);
    this_player()->setenv("awaiting_elective_skills", "1");
    this_player()->setenv("creation_step", "elective");
    this_player()->setenv("elective_picks_remaining", sprintf("%d", count));
    this_player()->setenv("elective_cats_allowed", cats);
    this_player()->remove_env("skill_menu_cat");
    show_skill_menu();
}

int do_elective_skill_pick(string str) {
    string skill_name;
    string cats;
    string cat;
    mapping sdata;
    int remaining;

    if((string)this_player()->getenv("awaiting_elective_skills") != "1") return 0;
    if(!str || !strlen(str)) {
        write("Enter a number from the list.");
        return 1;
    }
    skill_name = lower_case(str);
    sdata = (mapping)RIFTS_SKILLS_D->query_rifts_skill(skill_name);
    if(!sdata) {
        write("That is not a skill you can take here. Enter a number from the list.");
        return 1;
    }
    cats = (string)this_player()->getenv("elective_cats_allowed");
    cat = normalize_skill_category((string)sdata["category"]);
    if(cats && cats != "any" && strsrch(lower_case(cats), cat) == -1) {
        write("That skill is not in your allowed categories. Allowed: " + cats);
        return 1;
    }
    if((int)this_player()->query_skill(skill_name) > 0 ||
       (int)RIFTS_SKILLS_D->holds_bonus_skill(this_player(), skill_name)) {
        write("You already have that skill.");
        return 1;
    }
    RIFTS_SKILLS_D->grant_skill(this_player(), skill_name, 0);
    remaining = to_int((string)this_player()->getenv("elective_picks_remaining")) - 1;
    this_player()->setenv("elective_picks_remaining", sprintf("%d", remaining));
    write("Skill added: " + capitalize(skill_name));
    if(remaining <= 0) {
        this_player()->remove_env("awaiting_elective_skills");
        this_player()->remove_env("elective_picks_remaining");
        this_player()->remove_env("elective_cats_allowed");
        write("All elective skills taken.");
        do_secondary_skills_start();
    }
    return 1;
}

void do_secondary_skills_start() {
    string occ;
    int count;

    occ = lower_case((string)this_player()->getenv("rifts_occ"));
    if(!occ) occ = "none";
    count = get_secondary_count(occ);
    if(count <= 0) {
        finish_creation();
        return;
    }
    this_player()->setenv("awaiting_secondary_skills", "1");
    this_player()->setenv("creation_step", "secondary");
    this_player()->setenv("secondary_picks_remaining", sprintf("%d", count));
    this_player()->remove_env("skill_menu_cat");
    show_skill_menu();
}

int do_secondary_skill_pick(string str) {
    string skill_name;
    mapping sdata;
    int remaining;

    if((string)this_player()->getenv("awaiting_secondary_skills") != "1") return 0;
    if(!str || !strlen(str)) {
        write("Enter a number from the list.");
        return 1;
    }
    skill_name = lower_case(str);
    sdata = (mapping)RIFTS_SKILLS_D->query_rifts_skill(skill_name);
    if(!sdata) {
        write("That is not a skill you can take here. Enter a number from the list.");
        return 1;
    }
    if((int)this_player()->query_skill(skill_name) > 0 ||
       (int)RIFTS_SKILLS_D->holds_bonus_skill(this_player(), skill_name)) {
        write("You already have that skill.");
        return 1;
    }
    RIFTS_SKILLS_D->grant_skill(this_player(), skill_name, 0);
    remaining = to_int((string)this_player()->getenv("secondary_picks_remaining")) - 1;
    this_player()->setenv("secondary_picks_remaining", sprintf("%d", remaining));
    write("Skill added: " + capitalize(skill_name));
    if(remaining <= 0) {
        this_player()->remove_env("awaiting_secondary_skills");
        this_player()->remove_env("secondary_picks_remaining");
        write("All secondary skills taken.");
        finish_creation();
    }
    return 1;
}

// ── Creation finalisation ───────────────────────────────────────────────────

void finish_creation() {
    string region;
    string dest;
    object player;

    player = this_player();
    if((string)player->getenv("creation_step") == "done") return;
    /* Once only: the flag is set before granting, so a repeated call can
       never give a second kit. */
    if((string)player->getenv("start_package_given") != "1") {
        player->setenv("start_package_given", "1");
        RIFTS_START_D->grant_starting_package(player);
    }
    LANGUAGE_D->grant_native_languages(player);
    if((int)RIFTS_D->is_rifts_race((string)player->query_race()))
        player->setenv("TITLE", "");

    player->remove_env("awaiting_occ");
    player->remove_env("awaiting_alignment");
    player->remove_env("awaiting_region");
    player->remove_env("awaiting_elective_skills");
    player->remove_env("elective_picks_remaining");
    player->remove_env("elective_cats_allowed");
    player->remove_env("awaiting_secondary_skills");
    player->remove_env("secondary_picks_remaining");
    player->remove_env("skill_menu_cat");
    player->remove_env("awaiting_wp_choice");
    player->remove_env("wp_choice_ancient");
    player->remove_env("wp_choice_modern");
    player->remove_env("stats_rolled");
    player->remove_env("pending_race");
    player->remove_env("pending_alignment");
    player->setenv("creation_step", "done");

    dest = (string)player->query_primary_start();
    if((int)RIFTS_D->is_rifts_race((string)player->query_race())) {
        region = (string)player->getenv("rifts_region");
        if(!region || !strlen(region)) region = "americas";
        if(!dest || !strlen(dest)) {
            if(region == "americas")
                dest = CHITOWN_START;
            else if(region == "atlantis")
                dest = "/domains/Praxis/areas/splynn/splynn_entry";
            else if(region == "europe")
                dest = "/domains/newcamelot/areas/camelot_gate";
            else
                dest = "/domains/Praxis/rifts_welcome";
        }
        if(file_size(dest + ".c") <= 0)
            dest = "/domains/Praxis/rifts_welcome";
        /* The Chi-Town gate guards attack Coalition enemies on sight
           (WANTED_D->is_cs_enemy: every race but human, dog boy,
           CS psi-stalker). Those characters keep the Praxis outskirts. */
        if(dest == CHITOWN_START && (int)WANTED_D->is_cs_enemy(player) &&
           file_size(CHITOWN_BURBS_START + ".c") > 0) {
            dest = CHITOWN_BURBS_START;
            write("\nThe Coalition does not admit your kind at Chi-Town's gate. "
                  "You arrive among the refugee tents of the Chi-Town Burbs instead.");
        } else if(dest == CHITOWN_START && (int)WANTED_D->is_cs_enemy(player)) {
            dest = "/domains/Praxis/rifts_welcome";
            write("\nThe Coalition does not admit your kind at Chi-Town's gate. "
                  "You arrive on the outskirts of Praxis instead.");
        }
        player->set_primary_start(dest);
        write("\nA Rift tears open around you and reality reassembles.");
        write("You step onto Rifts Earth. Welcome, " + capitalize((string)player->query_race()) + ".");
        player->move_player(dest);
    } else {
        if(!dest || !strlen(dest)) dest = ROOM_START;
        player->set_primary_start(dest);
        write("\nYou enter the world.");
        player->move_player(dest);
    }
    arrival_guidance(player, (string)player->getenv("rifts_region"));
    catch("/cmds/mortal/_score"->cmd_score(""));
    if(creatorp(player))
        catch(WIZTOOLS_D->ensure_tools_after_creation(player));
    player->save_player();
}

/* First steps for the place the character actually arrived. */
private void arrival_guidance(object player, string region) {
    string where;

    where = environment(player) ? base_name(environment(player)) : "";
    write("");
    if(where == CHITOWN_START) {
        write("Getting started: you stand at the main gate of Chi-Town. The "
              "city lies north along the boulevard; the Burbs and the road "
              "out to the wilds lie south.");
    } else if(where == CHITOWN_BURBS_START) {
        write("Getting started: you are in the refugee camp of the Chi-Town "
              "Burbs, outside the city walls. Burb row lies west, Illinois "
              "Road south. The Coalition's gate guards to the north attack "
              "your kind on sight.");
    } else if(where == "/domains/Praxis/rifts_welcome") {
        write("Getting started: you are on the outskirts of Praxis. Talk to "
              "the survivor here (say hello). Praxis proper and Monument "
              "Square lie to the south.");
    } else if(region == "atlantis") {
        write("Getting started: you stand on the shores of Splynn, Atlantis. "
              "Use 'look' to see where you are and which way to go.");
    } else if(region == "europe") {
        write("Getting started: you stand at the gates of New Camelot. "
              "Use 'look' to see where you are and which way to go.");
    } else {
        write("Getting started: use 'look' to see where you are.");
    }
    if((string)player->getenv("kit_pending") &&
       sizeof((string)player->getenv("kit_pending")))
        write("Some of your starting equipment is too heavy for you to carry "
              "and is held for you. Type 'collect' when you have room.");
    write("Useful commands: look, help, score, who.");
}

/* ── Numbered creation menus (chargenui-20261125; numbers only, chargenorder-20261207) ── */

/* A menu number: 1..999 when str is all digits, 0 for "0", -1 otherwise
   (a name). No sscanf, so "2 black" can never count as 2. */
private int menu_number(string str) {
    int i;

    if(!str || !strlen(str) || strlen(str) > 3) return -1;
    for(i = 0; i < strlen(str); i++)
        if(str[i] < '0' || str[i] > '9') return -1;
    return to_int(str);
}

/* left = rerolls still available. just_rolled: the roll was made now. */
private void show_roll_menu(int left, int just_rolled) {
    if(left > 0) {
        write("Rerolls remaining: " + left + ".");
        write("  1. Reroll");
        write("  2. Keep this roll");
        write("1 to reroll, 2 to keep:");
        return;
    }
    if(just_rolled)
        write("That was your last reroll. No rerolls remain.");
    else
        write("No rerolls remain.");
    write("  2. Keep this roll");
    write("Enter a number:");
}

private int choose_roll_step(int n) {
    if(n == 1) {
        do_race_roll();
        return 1;
    }
    if(n == 2) return pick_stats_first("keep");
    if((int)this_player()->query_rolls() >= MAX_ROLLS)
        write("Enter 2 to keep this roll.");
    else
        write("1 to reroll, 2 to keep:");
    return 1;
}

private int choose_alignment_step(int n) {
    string name;

    name = (n > 0) ? alignment_name(n) : 0;
    if(!name) {
        write("Enter a number from 1 to 7.");
        return 1;
    }
    this_player()->remove_env("pending_alignment");
    return commit_alignment(n);
}

/* A bare number at any creation menu. Convenience, never advertised: a race typed by name at the
   original order's race list; race_refusal() still decides whether it may be taken. */
int number_cmd(string str) {
    string verb, full;

    verb = query_verb();
    if(menu_number(verb) >= 0) {
        if(str && sizeof(str)) return 0;
        return number_step(verb);
    }
    if(!original_order() || (string)this_player()->getenv("creation_step") != "race" ||
       (string)this_player()->query_race())
        return 0;
    full = lower_case(verb + ((str && sizeof(str)) ? " " + str : ""));
    /* Any race name gets its answer (a race not open to new characters is refused by name); other words are
       not creation input. */
    if(!(int)RIFTS_D->is_rifts_race(full) && member_array(full, (string *)RACE_D->query_races()) == -1)
        return 0;
    return number_step(full);
}

/* A save part-way through an earlier order (race first, or the older roll first) with no race taken yet
   moves to the original order at the roll. An earlier roll was a preview and is not kept; nothing else
   is lost. 1 when it moved (and showed the roll step). */
private int migrate_to_original() {
    string step;

    step = (string)this_player()->getenv("creation_step");
    if(original_order() || (string)this_player()->query_race()) return 0;
    if(step != "stats" && step != "race") return 0;
    this_player()->setenv("chargen_order", "original");
    this_player()->setenv("creation_step", "stats");
    this_player()->set_rolls(0);
    this_player()->remove_env("stats_rolled");
    this_player()->remove_env("pending_race");
    creation_prompt("stats");
    return 1;
}

int back_cmd(string str) {
    string step;

    if(str && sizeof(str)) return 0;
    step = (string)this_player()->getenv("creation_step");
    if((string)this_player()->getenv("awaiting_elective_skills") == "1" ||
       (string)this_player()->getenv("awaiting_secondary_skills") == "1") {
        if(!(string)this_player()->getenv("skill_menu_cat")) {
            write("There is no earlier step here.");
            return 1;
        }
        this_player()->remove_env("skill_menu_cat");
        show_skill_menu();
        return 1;
    }
    if(original_order()) {
        if(step == "stats" && (int)this_player()->query_rolls() < 1) {
            this_player()->setenv("creation_step", "region");
            creation_prompt("region");
            return 1;
        }
        if(step == "gender") {
            this_player()->setenv("creation_step", "stats");
            creation_prompt("stats");
            return 1;
        }
        if(step == "race" && !(string)this_player()->query_race()) {
            this_player()->setenv("creation_step", "gender");
            creation_prompt("gender");
            return 1;
        }
        write("There is no earlier available step here. Your roll stays as it is, and a chosen race stays fixed.");
        return 1;
    }
    if(step == "race" && !(string)this_player()->query_race()) {
        this_player()->setenv("creation_step", "region");
        this_player()->remove_env("pending_race");
        creation_prompt("region");
        return 1;
    }
    if(step == "alignment" && race_first()) {
        this_player()->remove_env("awaiting_alignment");
        this_player()->remove_env("pending_alignment");
        this_player()->setenv("creation_step", "stats");
        show_current_roll();
        return 1;
    }
    write("There is no earlier available step here; your race stays fixed.");
    return 1;
}

/* The menu number (or a race name from number_cmd) at the current creation step. */
private int number_step(string str) {
    string step;
    int n;

    step = (string)this_player()->getenv("creation_step");
    if(!step || step == "" || step == "done") return 0;
    str = lower_case(str);
    n = menu_number(str);
    if(step == "region" ||
       (string)this_player()->getenv("awaiting_region") == "1") {
        if(n == 1) return start_cmd("americas");
        if(n == 2) return start_cmd("europe");
        if(n == 3) return start_cmd("atlantis");
        write("Enter a number from 1 to 3.");
        return 1;
    }
    if((string)this_player()->getenv("awaiting_alignment") == "1")
        return choose_alignment_step(n);
    if((string)this_player()->getenv("awaiting_wp_choice") == "1") return wp_number(n);
    if((string)this_player()->getenv("awaiting_elective_skills") == "1" ||
       (string)this_player()->getenv("awaiting_secondary_skills") == "1")
        return skill_number(n);
    if(migrate_to_original()) return 1;
    if(original_order() && (step == "stats" || step == "gender" || step == "race"))
        return original_step(step, n, str);
    if(race_first() && step == "stats") return choose_roll_step(n);
    return 0;
}

/* ── Original order (chargenorder-20261207, owner 2026-12-07) ─────────────────
   zone, 5 rolls of plain 3d6 (first roll plus 4 rerolls, the last roll kept),
   male or female, race/RCC, alignment. The race adjusts the kept roll once,
   when it is confirmed (RIFTS_D->adjust_roll_for_race), then the body pools
   are computed. New creations carry chargen_order "original". */

private int original_order() {
    return (string)this_player()->getenv("chargen_order") == "original";
}

private void write_attributes(object p) {
    write(sprintf(" IQ:%-3d ME:%-3d MA:%-3d PS:%-3d\n PP:%-3d PE:%-3d PB:%-3d Spd:%-3d",
        (int)p->query_stats("IQ"), (int)p->query_stats("ME"),
        (int)p->query_stats("MA"), (int)p->query_stats("PS"),
        (int)p->query_stats("PP"), (int)p->query_stats("PE"),
        (int)p->query_stats("PB"), (int)p->query_stats("Spd")));
}

private void show_original_roll(int just_rolled) {
    object p;
    int left;

    p = this_player();
    write_attributes(p);
    left = ORIGINAL_ROLLS - (int)p->query_rolls();
    if(left > 0) {
        write("Rolls remaining: " + left + ".");
        write("  1. Reroll");
        write("  2. Keep this roll");
        write("1 to reroll, 2 to keep:");
        return;
    }
    write(just_rolled ? "That was your last roll." : "No rolls remain.");
    write("  2. Keep this roll");
    write("Enter a number:");
}

void do_original_roll() {
    object p;
    string *keys_arr;
    int i, rolls;

    p = this_player();
    rolls = (int)p->query_rolls();
    if(rolls >= ORIGINAL_ROLLS) {
        write("You have used all " + ORIGINAL_ROLLS + " rolls. Your last roll is kept.");
        show_original_roll(0);
        return;
    }
    keys_arr = ({ "IQ", "ME", "MA", "PS", "PP", "PE", "PB", "Spd" });
    for(i = 0; i < sizeof(keys_arr); i++)
        p->set_stats(keys_arr[i], roll_d6(3));
    p->set_stats("strength", (int)p->query_stats("PS"));
    p->set_stats("constitution", (int)p->query_stats("PE"));
    p->set_stats("intelligence", (int)p->query_stats("IQ"));
    p->set_stats("wisdom", (int)p->query_stats("ME"));
    p->set_stats("dexterity", (int)p->query_stats("PP"));
    p->set_stats("charisma", (int)p->query_stats("PB"));
    p->set_rolls(rolls + 1);
    p->setenv("stats_rolled", "1");
    write("\nRoll " + (rolls + 1) + " of " + ORIGINAL_ROLLS + " (3d6 each):");
    show_original_roll(1);
}

private int keep_original_roll() {
    if((int)this_player()->query_rolls() < 1) {
        write("You have not rolled yet. Enter 1 to roll.");
        return 1;
    }
    write("You keep this roll.");
    this_player()->setenv("creation_step", "gender");
    creation_prompt("gender");
    return 1;
}

private int set_original_gender(string g) {
    if(g != "male" && g != "female") {
        write("Enter 1 for male or 2 for female.");
        return 1;
    }
    this_player()->set_gender(g);
    write("You are " + g + ".");
    this_player()->setenv("creation_step", "race");
    creation_prompt("race");
    return 1;
}

/* The race adjusts the kept 3d6 roll once; then the body pools. */
private void apply_original_adjustment(string race) {
    object p;
    mapping roll, adj;
    string *keys_arr;
    int i;

    p = this_player();
    adj = 0;
    if((int)RIFTS_D->is_rifts_race(race)) {
        roll = ([]);
        keys_arr = ({ "IQ", "ME", "MA", "PS", "PP", "PE", "PB", "Spd" });
        for(i = 0; i < sizeof(keys_arr); i++)
            roll[keys_arr[i]] = (int)p->query_stats(keys_arr[i]);
        adj = (mapping)RIFTS_D->adjust_roll_for_race(race, roll);
    }
    if(adj) {
        keys_arr = keys(adj);
        for(i = 0; i < sizeof(keys_arr); i++)
            p->set_stats(keys_arr[i], adj[keys_arr[i]]);
        write("Your race adjusts the attributes you rolled:");
        write_attributes(p);
    } else
        write("Your attributes stay as rolled.");
    apply_race_body_pools(race);
}

private int pick_original_race(string str) {
    string why;

    if(!str || !sizeof(str)) {
        write("Enter a number from the list.");
        return 1;
    }
    why = race_refusal(str);
    if(why) {
        write(why);
        return 1;
    }
    if((int)RIFTS_D->is_rifts_race(str))
        write("\n" + (string)RIFTS_D->query_race_description(str) + "\n");
    commit_race(str);
    write("Race confirmed: " + capitalize(str) + ".");
    apply_original_adjustment(str);
    this_player()->setenv("creation_step", "alignment");
    do_alignment_start();
    return 1;
}

/* The bare numbers at the roll, gender and race steps of the original order. n is the menu number, -1 for a
   race typed by name (number_cmd passes a name only when it is a race). */
private int original_step(string step, int n, string str) {
    string *races;
    int rolls;

    if(step == "stats") {
        if(n == 1) {
            do_original_roll();
            return 1;
        }
        if(n == 2) return keep_original_roll();
        rolls = (int)this_player()->query_rolls();
        if(rolls < 1) write("Enter 1 to roll.");
        else if(rolls >= ORIGINAL_ROLLS) write("Enter 2 to keep this roll.");
        else write("1 to reroll, 2 to keep:");
        return 1;
    }
    if(step == "gender") {
        if(n == 1) return set_original_gender("male");
        if(n == 2) return set_original_gender("female");
        write("Enter 1 for male or 2 for female.");
        return 1;
    }
    if(step == "race") {
        if(n == -1) return pick_original_race(str);
        races = numbered_races();
        if(n < 1 || n > sizeof(races)) {
            write("Enter a number from 1 to " + sizeof(races) + ".");
            return 1;
        }
        return pick_original_race(races[n - 1]);
    }
    return 0;
}

// ── Race list ───────────────────────────────────────────────────────────────

/* The races a new character may choose, alphabetical, for numbering. The
   order is presentation only; RIFTS_D keeps its own registry order. */
private string *numbered_races() {
    string *r;

    r = (string *)RIFTS_D->query_rifts_races() - UNOPENED_RACES;
    return sort_array(r, 1);
}

private void show_race_list() {
    string *rifts_races, *all_races, *other_races;
    string line;
    int i;

    rifts_races = numbered_races();
    all_races = (string *)RACE_D->query_races();
    other_races = all_races - (string *)RIFTS_D->query_rifts_races();
    other_races -= UNOPENED_RACES;
    /* Retired legacy NM3 races are hidden from mortals entirely. */
    if(!creatorp(this_player()))
        other_races -= RETIRED_LEGACY_RACES;

    write("\n=== RIFTS EARTH: PLAYABLE RACES ===");
    /* Rows are 77 columns: sent unwrapped ("N" class), as the legacy
       section below already is, so a row never splits mid-entry. */
    line = "";
    for(i = 0; i < sizeof(rifts_races); i++) {
        line += sprintf("%2d. %-21s", i + 1, rifts_races[i]);
        if(i % 3 == 2 || i == sizeof(rifts_races) - 1)
            line += "\n";
        else
            line += " ";
    }
    message("Ninfo", line, this_player());
    if(sizeof(other_races)) {
        write("=== Legacy races (creator testing only) ===");
        message("Ninfo", format_page(other_races, 4), this_player());
    }
    write("=====================================");
    if(original_order() && !(string)this_player()->query_race())
        write("Type back to return to the previous step.");
    write("Enter a number:");
}

int read(string str) {
    string step;

    step = (string)this_player()->getenv("creation_step");
    if(step != "race") {
        notify_fail("Type read list during race selection.\n");
        return 0;
    }
    if(!str) {
        notify_fail("What do you want to read? Try: read list\n");
        return 0;
    }
    if(str != "list") {
        notify_fail("That is not here to be read.\n");
        return 0;
    }
    show_race_list();
    return 1;
}

void reset() {
    ::reset();
    /* nogm-20261207 (owner 2026-12-07): no Gamemaster in character creation. */
}
