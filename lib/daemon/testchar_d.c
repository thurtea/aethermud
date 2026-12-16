/* /daemon/testchar_d.c
   testchar-20261126: a wizard's designated mortal TEST character and named presets (owner decisions
   P1-P3 in docs/owner-decisions.md). Never demotes a wizard and never touches any other character.

   Designation is a handshake that proves one person controls both characters:
     1. the wizard (creatorp) types 'testchar designate <name>' while <name> is online and mortal;
     2. within 10 minutes <name>, logged in as itself, types 'testchar accept <wizard>'.
   The character is then marked with setenv("test_character_of", <wizard>) (saved with it) and recorded
   here. 'testchar apply <preset>' acts only on that character, only while it is online, mortal and still
   carries the mark. Presets run the existing staff commands (setrcc, setocc, grantskills, advance,
   setskill, give) as the wizard, so their own checks and messages apply. Reset is playerwipe + chargen. */

#include <std.h>

inherit DAEMON;

#define SAVE_FILE "/daemon/save/testchar_d"
#define PENDING_TIME 600

mapping __Designated;          /* wizard name : test character name (saved) */
static mapping __Pending;      /* character name : ({ wizard name, time }) */

string designate(object wiz, string ch);
string accept(object who, string wizname);
string clear_designation(object wiz);
string apply_preset(object wiz, string preset);
mapping query_presets();

/* name : ([ race, occ, level, skills ({ ({ skill, pct }) }), items ({ paths }) ]); existing values only */
#define PRESETS ([ \
  "scout" : ([ "race" : "human", "occ" : "wilderness scout", "level" : 3, \
               "skills" : ({ ({ "swimming", 60 }) }), "items" : ({ }) ]), \
  "headhunter" : ([ "race" : "human", "occ" : "headhunter", "level" : 5, \
               "skills" : ({ }), "items" : ({ "/domains/Praxis/equipment/e_clip" }) ]), \
  "atlantean" : ([ "race" : "atlantean", "occ" : "tattoo warrior", "level" : 1, \
               "skills" : ({ }), "items" : ({ }) ]) ])

void create() {
    daemon::create();
    __Designated = ([]);
    __Pending = ([]);
    if(file_exists(SAVE_FILE + ".o")) restore_object(SAVE_FILE);
    if(!mapp(__Designated)) __Designated = ([]);
}

private void save_me() { catch(unguarded((: save_object, SAVE_FILE :))); }      /* the shop_d pattern: daemons save through unguarded() */

mapping query_presets() { return PRESETS; }

string query_test_char(string wizname) { return wizname ? __Designated[wizname] : 0; }

string designate(object wiz, string ch) {
    object t;

    if(!wiz || !userp(wiz) || !creatorp(wiz)) return "Only staff can designate a test character.";
    if(!ch || !sizeof(ch)) return "Syntax: testchar designate <name>";
    ch = lower_case(ch);
    if(ch == (string)wiz->query_name()) return "You cannot designate yourself.";
    if(!(t = find_player(ch))) return capitalize(ch) + " is not online. Log the test character in first.";
    if(creatorp(t)) return capitalize(ch) + " is staff, not a mortal test character.";
    __Pending[ch] = ({ (string)wiz->query_name(), time() });
    return "Now log in as " + capitalize(ch) + " and type: testchar accept " + (string)wiz->query_name() +
        "  (within 10 minutes). Nothing is changed until then.";
}

string accept(object who, string wizname) {
    mixed *p;
    string me;

    if(!who || !userp(who) || creatorp(who)) return "Only a mortal character can accept.";
    if(!wizname || !sizeof(wizname)) return "Syntax: testchar accept <wizard>";
    wizname = lower_case(wizname); me = (string)who->query_name();
    p = __Pending[me];
    if(!p || p[0] != wizname || time() - p[1] > PENDING_TIME)
        return "There is no current request from " + capitalize(wizname) + ". Ask them to type testchar designate " + me + " again.";
    map_delete(__Pending, me);
    __Designated[wizname] = me;
    who->setenv("test_character_of", wizname);
    save_me();
    return "You are now " + capitalize(wizname) + "'s test character. Staff presets may change your race, OCC, level, skills and items.";
}

string clear_designation(object wiz) {
    string ch;
    object t;

    if(!wiz || !creatorp(wiz)) return "Only staff can clear a test character.";
    if(!(ch = __Designated[(string)wiz->query_name()])) return "You have no designated test character.";
    map_delete(__Designated, (string)wiz->query_name());
    save_me();
    if((t = find_player(ch)) && (string)t->getenv("test_character_of") == (string)wiz->query_name())
        t->remove_env("test_character_of");
    return capitalize(ch) + " is no longer your test character.";
}

/* ({ the designated character, or 0, and why not }): online, mortal and still marked for this wizard. */
private mixed *target_of(object wiz) {
    string ch, wn;
    object t;

    wn = (string)wiz->query_name();
    if(!(ch = __Designated[wn])) return ({ 0, "You have no designated test character (testchar designate <name>)." });
    if(!(t = find_player(ch))) return ({ 0, capitalize(ch) + " is not online." });
    if(creatorp(t)) return ({ 0, capitalize(ch) + " is staff now; refused." });
    if((string)t->getenv("test_character_of") != wn) return ({ 0, capitalize(ch) + " no longer carries your test-character mark; refused." });
    return ({ t, "" });
}

string apply_preset(object wiz, string preset) {
    mapping p;
    object t;
    mixed *tg;
    string ch;
    mixed *sk;
    string *items, *errs;
    int i, lvl, n;

    if(!wiz || !userp(wiz) || !creatorp(wiz) || this_player() != wiz) return "Only staff can apply a preset.";
    if(!preset || !(p = PRESETS[preset])) return "Unknown preset. Presets: " + implode(sort_array(keys(PRESETS), 1), ", ") + ".";
    tg = target_of(wiz);
    if(!(t = tg[0])) return tg[1];
    ch = (string)t->query_name();
    write("Applying preset '" + preset + "' to " + capitalize(ch) + " with the staff commands:\n");
    errs = ({});
    /* each command runs on its own: an error in one is reported and never skips the rest */
    if(catch("/cmds/adm/_setrcc"->cmd_setrcc(ch + " " + p["race"]))) errs += ({ "setrcc" });
    if(catch("/cmds/adm/_setocc"->cmd_setocc(ch + " " + p["occ"]))) errs += ({ "setocc" });
    if(catch("/cmds/adm/_grantskills"->cmd_grantskills(ch))) errs += ({ "grantskills" });
    lvl = p["level"];
    for(i = 0; i < 4 && (int)t->query_level() < lvl; i++) {
        n = lvl - (int)t->query_level(); if(n > 5) n = 5;
        if(catch("/cmds/adm/_advance"->cmd_advance(ch + " " + n))) { errs += ({ "advance" }); break; }
    }
    sk = p["skills"];
    for(i = 0; i < sizeof(sk); i++) if(catch("/cmds/adm/_setskill"->cmd_setskill(ch + " " + sk[i][0] + " " + sk[i][1]))) errs += ({ "setskill" });
    items = p["items"];
    for(i = 0; i < sizeof(items); i++) if(catch("/cmds/adm/_give"->cmd_give(items[i] + " to " + ch))) errs += ({ "give" });
    return "Preset '" + preset + "' applied as far as the commands above allowed. Level now " + (int)t->query_level() + "." +
        (sizeof(errs) ? " These commands failed (see log/runtime): " + implode(errs, ", ") + "." : "");
}
