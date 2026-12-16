/* /daemon/magic_words_d.c
   casting-20261127: one place that turns typed words into a spell or a
   psionic power, so every spell and power can be used with no prefix.

     armorofithan              one word: spaces dropped, "of" kept
     armorofithan thurtea      one word, then a target
     armor of ithan thurtea    the spaced name still works
     bioregeneration           hyphens are optional
     telepathy thurtea hello   telepathy keeps its message form

   Rules (owner t15u, 2026-11-27):
   - Existing commands, souls and channels are tried first (std/living.c
     cmd_hook); this daemon is reached only from daemon/chat.c fall-through
     and from the few shortcut commands that forward to it.
   - A word the character does not know returns 0, so the player gets the
     game's normal "What?" (delegated default, owner may override).
   - Same name as a spell and a psionic: the spell if the character knows
     it, otherwise the psionic. "cast" and "psi" force their own kind.
   - No target: room, self, area and touch ranges act on the room or the
     caster; single and remote ranges use the current combat opponent, or
     print "<Name> at whom?  Syntax: <word> <target>".
   - A target name that matches no one: "You don't see that here." and no
     cost (_cast.c, _psi.c).
   - Words that are already commands (fly, psisword, telemechanics, wish,
     burn, fear, fireball, freeze, tongues, telekinesis, senseevil) ask this
     daemon first; staff commands teleport and locate stay, and staff use
     teleportspell and locatespell.
   - PPE, ISP, APM and the introduce rule stay in _cast.c and _psi.c.
   psiknight-20261129 (owner 2026-11-29): a Cyber-Knight summons the
   psionic psi-sword with "psi-sword" typed alone (or psisword, its
   command) and with "psi psi-sword"; both run the Cyber-Knight toggle in
   /cmds/mortal/_psisword.c (cost, duration and messages unchanged).
   Everyone else keeps the rules above. */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

#define CAST_CMD "/cmds/mortal/_cast"
#define PSI_CMD  "/cmds/mortal/_psi"

private mapping SpellKeys, PsiKeys;

/* Leading and trailing spaces off. */
string tidy(string s) {
    if(!s) return "";
    while(sizeof(s) && s[0] == ' ') s = s[1..];
    while(sizeof(s) && s[<1] == ' ') s = s[0..<2];
    return s;
}

/* "Armor of Ithan" -> "armorofithan", "bio-regeneration" -> "bioregeneration" */
string word_key(string s) {
    if(!s) return "";
    s = lower_case(s);
    s = replace_string(s, " ", "");
    s = replace_string(s, "-", "");
    s = replace_string(s, "_", "");
    s = replace_string(s, "'", "");
    return s;
}

/* The one-word form shown in lists and help. */
string one_word(string name) { return word_key(name); }

private void build_keys() {
    string *names;
    int i;

    SpellKeys = ([]);
    PsiKeys = ([]);
    names = (string *)RIFTS_SPELLS_D->query_all_spells();
    for(i = 0; i < sizeof(names); i++) SpellKeys[word_key(names[i])] = names[i];
    names = (string *)RIFTS_PSIONICS_D->query_all_psionics();
    for(i = 0; i < sizeof(names); i++) PsiKeys[word_key(names[i])] = names[i];
}

void create() { ::create(); build_keys(); }

/* Spell or psionic name for typed words, through the daemons' own aliases
   (invis, ithan, goe, mindblock, ...) and then the one-word key. */
string spell_for(string words) {
    string n;

    if(!SpellKeys) build_keys();
    if(!words || !sizeof(words)) return 0;
    /* the exact one-word key first, so no daemon alias can steal it */
    n = SpellKeys[word_key(words)];
    if(n && (mapping)RIFTS_SPELLS_D->query_spell(n)) return n;
    n = (string)RIFTS_SPELLS_D->normalize_spell_name(lower_case(words));
    if((mapping)RIFTS_SPELLS_D->query_spell(n)) return n;
    return 0;
}

string psionic_for(string words) {
    string n;

    if(!PsiKeys) build_keys();
    if(!words || !sizeof(words)) return 0;
    n = PsiKeys[word_key(words)];
    if(n && (mapping)RIFTS_PSIONICS_D->query_psionic(n)) return n;
    n = (string)RIFTS_PSIONICS_D->normalize_psionic_name(lower_case(words));
    if((mapping)RIFTS_PSIONICS_D->query_psionic(n)) return n;
    return 0;
}

private int knows_spell(object who, string n) {
    return n && (int)RIFTS_D->is_rifts_race((string)who->query_race()) &&
        (int)RIFTS_D->player_has_magic_access(who) &&
        (int)RIFTS_D->player_knows_spell(who, n);
}

private int knows_psionic(object who, string n) {
    return n && (int)RIFTS_D->is_rifts_race((string)who->query_race()) &&
        (int)RIFTS_D->player_has_psi_access(who) &&
        (int)RIFTS_D->player_knows_psionic(who, n);
}

/* The current opponent: an attacker in the room, else someone attacking us. */
object combat_opponent(object who) {
    object *inv, *atk;
    int i;

    if(!who || !environment(who)) return 0;
    atk = (object *)who->query_attackers();
    for(i = 0; atk && i < sizeof(atk); i++)
        if(atk[i] && environment(atk[i]) == environment(who)) return atk[i];
    inv = all_inventory(environment(who));
    for(i = 0; i < sizeof(inv); i++) {
        if(!inv[i] || !living(inv[i]) || inv[i] == who) continue;
        atk = (object *)inv[i]->query_attackers();
        if(atk && member_array(who, atk) != -1) return inv[i];
    }
    return 0;
}

private int needs_target(string range) { return range == "single" || range == "remote"; }

/* kind "spell" or "psionic"; word is what the player typed, for the syntax hint. */
private int use_power(string kind, string name, string word, string target) {
    mapping d;
    object opp;

    if(target) {
        target = tidy(target);
        if(sizeof(target) > 3 && target[0..2] == "at ") target = tidy(target[3..]);
        if(!sizeof(target)) target = 0;
    }
    if(kind == "psionic" && name == "telepathy" && target && strsrch(target, " ") > 0)
        return (int)PSI_CMD->do_telepathy(target);
    d = (kind == "spell") ? (mapping)RIFTS_SPELLS_D->query_spell(name)
                          : (mapping)RIFTS_PSIONICS_D->query_psionic(name);
    if(!d) return 0;
    if(!target && needs_target((string)d["range"])) {
        opp = combat_opponent(this_player());
        if(!opp) {
            write(capitalize(name) + " at whom?  Syntax: " + word + " <target>\n");
            return 1;
        }
        return (kind == "spell") ? (int)CAST_CMD->cast_spell_at(name, opp)
                                 : (int)PSI_CMD->use_psionic_at(name, opp);
    }
    if(kind == "spell")
        return (int)CAST_CMD->cmd_cast(target ? name + " at " + target : name);
    return (int)PSI_CMD->cmd_psi(target ? name + " at " + target : name);
}

/* What the typed line means for this character, without doing it:
   ({ kind, name, word, rest }) or 0.  kind is "spell" or "psionic".
   Longest leading run of words that names a power the character knows
   wins; the rest is the target.  A trailing "spell" or "psi" on the word
   (flyspell, teleportspell, psiswordpsi) forces that kind; it is the
   documented way round a word that is your own command. */
mixed *resolve(object me, string str) {
    string *w, *orig;
    string part, sp, ps, rest, k;
    int i, n;

    if(!me || !str) return 0;
    orig = explode(str, " ") - ({ "" });
    if(!(n = sizeof(orig))) return 0;
    w = explode(lower_case(implode(orig, " ")), " ");
    for(i = n; i >= 1; i--) {
        part = implode(w[0..i-1], " ");
        if(part == "at") continue;
        rest = (i < n) ? implode(orig[i..], " ") : 0;
        k = word_key(part);
        sp = spell_for(part);
        ps = psionic_for(part);
        if(knows_spell(me, sp))   return ({ "spell", sp, k, rest });
        if(knows_psionic(me, ps)) return ({ "psionic", ps, k, rest });
        if(i == 1 && sizeof(k) > 5 && k[<5..] == "spell") {
            sp = spell_for(k[0..<6]);
            if(knows_spell(me, sp)) return ({ "spell", sp, k, rest });
        }
        if(i == 1 && sizeof(k) > 3 && k[<3..] == "psi") {
            ps = psionic_for(k[0..<4]);
            if(knows_psionic(me, ps)) return ({ "psionic", ps, k, rest });
        }
    }
    return 0;
}

/* psiknight-20261129: the Cyber-Knight OCC, as _psisword.c checks it. */
int is_cyber_knight(object who) {
    string occ;

    if(!who) return 0;
    occ = lower_case("" + (string)who->getenv("rifts_occ"));
    return strsrch(occ, "cyber-knight") != -1 || strsrch(occ, "cyber knight") != -1;
}

/* psiknight-20261129: "psi-sword" (any spelling that reduces to psisword)
   with nothing after it, typed by a Cyber-Knight, runs the Cyber-Knight
   psi-sword toggle.  Returns 0 for anyone else, so the usual rules apply. */
int ck_psi_sword(object who, string word, string rest) {
    if(!who || !word || !is_cyber_knight(who)) return 0;
    if(word_key(word) != "psisword") return 0;
    if(rest && sizeof(tidy(rest))) return 0;
    return (int)"/cmds/mortal/_psisword"->cmd_psisword("");
}

/* Full typed line.  Returns 0 (so the game says "What?") when nothing the
   character knows matches. */
int try_words(string str) {
    mixed *r;
    string *w;

    w = explode(str ? str : "", " ") - ({ "" });
    if(sizeof(w) == 1 && ck_psi_sword(this_player(), w[0], 0)) return 1;
    r = resolve(this_player(), str);
    if(!r) return 0;
    return use_power(r[0], r[1], r[2], r[3]);
}

/* For shortcut commands like telekinesis that already exist: same rules,
   but report whether anything known matched so the caller can keep its
   old message. */
int try_named(string name, string args) {
    return try_words(args && sizeof(args) ? name + " " + args : name);
}

/* Column list that never cuts a label: column width comes from the longest
   label, the number of columns from the player's SCREEN width (default 75). */
string columns(string *labels) {
    int w, cols, i, scr;
    string out, s;

    if(!labels || !sizeof(labels)) return "";
    for(i = 0; i < sizeof(labels); i++) if(sizeof(labels[i]) > w) w = sizeof(labels[i]);
    w += 2;
    s = this_player() ? (string)this_player()->getenv("SCREEN") : 0;
    scr = s ? to_int(s) : 75;
    if(scr < 20) scr = 75;
    cols = (scr - 2) / w;
    if(cols < 1) cols = 1;
    out = "";
    for(i = 0; i < sizeof(labels); i++) {
        if(i % cols == 0) out += "  ";
        if(i % cols == cols - 1 || i == sizeof(labels) - 1) out += labels[i] + "\n";
        else out += sprintf("%-*s", w, labels[i]);
    }
    return out[0..<2];
}
