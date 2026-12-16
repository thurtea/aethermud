/* /domains/Praxis/npcs/chargen_guide.c
   UNUSED since nogm-20261207 (owner 2026-12-07): no room clones the Gamemaster any more
   (domains/Praxis/setter.c and rifts_welcome.c). The file is kept in the tree on purpose.

   Gamemaster NPC: conversational walkthrough for Rifts chargen.

   Output is plain text (owner color policy: no color outside the documented
   exceptions). It uses message("info") rather than tell_object() so it never
   depends on how tell_object() is classed. Prose has no hard line breaks;
   wrap() flows it at the player's screen width.

   The Gamemaster only talks to characters who are still in creation. The
   completion test mirrors the authoritative one in domains/Praxis/setter.c
   init(): creation_step "done", or a race with no creation_step at all
   (characters made before step tracking). Speech triggers match whole
   words, so "this" or "which" no longer count as "hi". */

#include <std.h>

inherit MONSTER;

/* Player objects already greeted. NM3 rooms move their contents out and
   back once after loading (std/room.c reinitiate), which re-runs init(),
   so the automatic greeting is limited to once per player object. Asking
   ('status', 'help creation', ...) always answers. */
static mapping __Greeted;

private void tell_player(object tp, string msg) {
    if(!tp || !objectp(tp)) return;
    message("info", "The Gamemaster says: " + msg, tp);
}

private string query_creation_step(object tp) {
    string step;

    if(!tp) return "";
    step = (string)tp->getenv("creation_step");
    if(!step || !sizeof(step)) return "region";
    return step;
}

private int creation_done(object tp) {
    string step;

    if(!tp) return 1;
    step = (string)tp->getenv("creation_step");
    if(step == "done") return 1;
    if((!step || step == "") && tp->query_race()) return 1;
    return 0;
}

/* Lower case, punctuation to spaces, single spaces, padded with a space at
   each end so phrases can be matched as whole words: " hi ". */
private string word_string(string str) {
    string out;
    int i, c;

    out = " ";
    str = lower_case(str);
    for(i = 0; i < strlen(str); i++) {
        c = str[i];
        if((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
            out += str[i..i];
        else if(out[strlen(out)-1] != ' ')
            out += " ";
    }
    if(out[strlen(out)-1] != ' ') out += " ";
    return out;
}

private int has_phrase(string words, string phrase) {
    return strsrch(words, " " + phrase + " ") != -1;
}

private void tell_current_step(object tp) {
    string step;
    string race;
    string occ;
    int rf;

    step = query_creation_step(tp);
    /* Characters saved part-way through the earlier stats-first order keep
       that order (setter.c); every new creation is race first. */
    rf = ((string)tp->getenv("chargen_order") == "race_first");
    race = (string)tp->query_race();
    occ = (string)tp->getenv("rifts_occ");
    switch(step) {
    case "region":
        tell_player(tp,
            "First, choose your starting zone.\n"
            "  choose 1   The Americas (Chi-Town)\n"
            "  choose 2   Europe (New Camelot)\n"
            "  choose 3   Atlantis (Splynn market shores)\n");
        break;
    case "stats":
        if(rf)
            tell_player(tp,
                "Your race is confirmed. Your attributes are rolled with its "
                "dice: one roll plus five rerolls.\n"
                "  choose 1   reroll\n"
                "  choose 2   accept this roll\n"
                "  cancel     changes nothing; your race and roll stay as they are\n");
        else
            tell_player(tp,
                "Roll your attributes.\n"
                "  pick roll         roll 3d6 for each attribute\n"
                "  pick reroll       roll again (up to 5 rerolls)\n");
        break;
    case "race":
        if(rf)
            tell_player(tp,
                "Choose a playable race, then confirm it.\n"
                "  read list               show the numbered race list\n"
                "  choose <number>         select a race (or choose <race name>)\n"
                "  choose 1 / choose 2     then confirm it, or go back to the list\n"
                "  cancel                  drop the selection; nothing is changed\n");
        else
            tell_player(tp,
                "Pick a playable race.\n"
                "  read list         show races\n"
                "  pick <race>       choose your race\n"
                "  pick reroll       roll your attributes again\n");
        break;
    case "alignment":
        tell_player(tp,
            "Choose a Palladium alignment.\n"
            "  choose <1-7>          select one, for example: choose 2\n"
            "  choose 1 / choose 2   then confirm it, or go back to the list\n");
        break;
    case "occ":
        tell_player(tp,
            "Choose an Occupational Character Class (OCC).\n"
            "  list occs         list classes open to you\n"
            "  pick occ <name>   choose your class\n"
            "  no occ            play as a racial character only\n");
        break;
    case "wp":
        tell_player(tp,
            "Choose the weapon proficiencies (W.P.) your OCC grants.\n"
            "  pick wp <name>   for example: pick wp sword\n"
            "The list of open choices is shown with each prompt.\n");
        break;
    case "elective":
        tell_player(tp,
            "Pick your elective skills from the categories shown.\n"
            "  skills <category>   list a category\n"
            "  pick skill <name>   choose each skill\n");
        break;
    case "secondary":
        tell_player(tp,
            "Pick your secondary skills.\n"
            "  skills <category>   list a category\n"
            "  pick skill <name>   choose each skill\n");
        break;
    default:
        tell_player(tp,
            "Say 'help creation' for the full sequence, or 'status' for "
            "where you are now.\n");
        break;
    }
    if(race && sizeof(race))
        tell_player(tp, "Race so far: " + race + ".\n");
    if(occ && sizeof(occ) && occ != "none")
        tell_player(tp, "OCC so far: " + occ + ".\n");
}

void create() {
    ::create();
    set_name("Gamemaster");
    set_id(({ "gamemaster", "guide", "gm", "host" }));
    set_short("a Rifts Gamemaster");
    set_long(
        "A calm figure in Coalition-surplus gear with a data slate.\n"
        "They guide new arrivals through character creation step by step.\n"
        "Say 'help creation', 'status', 'what next', or ask about race,\n"
        "OCC, alignment, or skills.");
    set_level(1);
    set_aggressive(0);
    set_moving(0);
    set_gender("neutral");
    set_race("human");
    set_alignment(0);
    set_property("position_str", "waits patiently with a data slate.");
}

void init() {
    object tp;

    tp = this_player();
    if(!tp || !living(tp) || !interactive(tp)) return;
    if(creation_done(tp)) return;
    if(!__Greeted) __Greeted = ([]);
    __Greeted = filter(__Greeted, (: objectp($1) :));
    if(__Greeted[tp]) return;
    __Greeted[tp] = 1;
    call_out("greet", 1, tp);
}

void greet(object tp) {
    if(!environment(this_object())) return;
    if(!tp || !objectp(tp) || environment(tp) != environment(this_object()))
        return;
    if(creation_done(tp)) return;
    /* The room has just printed the current step, so only introduce. */
    tell_player(tp,
        "Welcome to the void. I can walk you through creation one step "
        "at a time. Say 'status' or 'what next' for your current step.\n");
}

void catch_tell(string str) {
    object tp;
    string w;
    string a;
    string mid;
    string b;

    /* Matches both say formats:
         Name says, "text"            (no language, wizards)
         Name says in American, "text" */
    if(sscanf(str, "%s says%s\"%s\"", a, mid, b) != 3) return;
    tp = this_player();
    if(!tp || tp == this_object() || !interactive(tp)) return;
    if(creation_done(tp)) return;
    w = word_string(b);

    if(has_phrase(w, "status") || has_phrase(w, "what next") ||
       has_phrase(w, "where am i")) {
        tell_current_step(tp);
        return;
    }
    if(has_phrase(w, "help creation") || has_phrase(w, "help chargen")) {
        tell_player(tp,
            "Full creation sequence:\n"
            "  1. starting zone: choose 1, 2 or 3\n"
            "  2. race: choose <number> or choose <race name>, then choose 1\n"
            "     to confirm it (choose 2 or cancel goes back)\n"
            "  3. attributes, rolled with your race's dice: choose 1 to\n"
            "     reroll (five rerolls), choose 2 to accept\n"
            "  4. alignment: choose <1-7>, then choose 1 to confirm it\n"
            "  5. any elective and secondary skill picks your character has\n"
            "     (skills <category>, pick skill <name>)\n"
            "  6. finish: gear and ID card arrive automatically\n\n"
            "There is no OCC step. Where your race allows one, an RP-Wizard\n"
            "grants an OCC in play. Say 'status' at any time for the step\n"
            "you are on now.\n");
        return;
    }
    if(has_phrase(w, "help race")) {
        tell_player(tp,
            "Type 'read list' to see the numbered races, then 'choose "
            "<number>' or 'choose <race name>', and 'choose 1' to confirm. "
            "Once confirmed your race is fixed. Some races restrict which "
            "OCCs an RP-Wizard may grant later.\n");
        return;
    }
    if(has_phrase(w, "help occ") || has_phrase(w, "help class")) {
        tell_player(tp,
            "Creation has no OCC step. Where your race allows an "
            "Occupational Character Class, an RP-Wizard grants it in play. "
            "Attribute minimums apply.\n");
        return;
    }
    if(has_phrase(w, "help alignment")) {
        tell_player(tp,
            "During the alignment step type 'choose <1-7>', for "
            "example 'choose 2', then 'choose 1' to confirm it. The seven "
            "choices are listed there.\n");
        return;
    }
    if(has_phrase(w, "help skills")) {
        tell_player(tp,
            "After alignment the game prompts for any elective skills, "
            "then secondary skills. Use 'skills <category>' to list a "
            "category and 'pick skill <name>' for each choice.\n");
        return;
    }
    if(has_phrase(w, "hello") || has_phrase(w, "hi") ||
       has_phrase(w, "help")) {
        tell_player(tp,
            "Say 'status', 'help creation', 'help race', 'help occ', "
            "or 'help skills'.\n");
        tell_current_step(tp);
    }
}
