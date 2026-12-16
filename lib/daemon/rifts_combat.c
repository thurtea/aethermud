/* /daemon/rifts_combat.c */
/* AetherMUD  -  Palladium combat statistics and damage daemon */
/* Provides APM, initiative, strike, parry, dodge, damage bonuses, */
/* armor drain chain, autoparry, autododge, and death thresholds. */

#include <daemons.h>

#define ROUND_DURATION 15
/* 1 point of Mega-Damage = 100 points of S.D.C. or hit points (Rifts main book; owner 2026-11-30: the book rule, for
   every Mega-Damage attack). The one conversion constant: spells and powers (apply_md_to_body), melee, ranged and
   power attacks (apply_rifts_damage) and vehicle weapons (apply_vehicle_mdc_damage). */
#define MD_TO_SDC 100

/* combatfeel-20261210 (owner 2026-12-10): fast automatic combat. A combat turn comes every COMBAT_TURN seconds; in
   each turn every combatant makes all its attacks per melee (query_apm) from its own heart beat, so the two sides go
   back and forth on their heart beats. who -> ({ attacks_left_this_turn, turn_start_time }) */
/* owner 2026-12-11: two seconds was far too slow; a turn every heart beat (1 second, the driver's heart beat). */
#define COMBAT_TURN 1
/* Guide (magic attacks per melee): two low level spells per melee (15 seconds) in combat. */
#define SPELLS_PER_MELEE 2
private mapping rifts_round_data;

/* combatfeel-20261210: attacks a spell, psionic power, throw or flee took after this turn's attacks were already
   made; they come off the next turn. who -> number owed. */
private mapping power_hold;
/* combatfeel-20261210: times of the spells cast in combat, for SPELLS_PER_MELEE. who -> ({ time, ... }) */
private mapping spell_times;
/* combatfeel-20261210: set only while rifts_melee_attack runs apply_rifts_damage with the strike it already rolled. */
private int __preset_strike;
/* crits-20261211: 1 while rifts_melee_attack resolves a natural (unmodified) 20 */
private int __preset_natural;
/* mdweapons-20261130: set only while apply_power_damage runs apply_rifts_damage for a power's own damage. */
private int __pw_active, __pw_md;
/* grenades-20261208: set only while apply_blast_damage runs; a blast is never parried or dodged and adds no P.S. bonus. */
private int __pw_blast;

/* grenades-20261208 (owner 2026-12-08, N2 Q7): a smoke cloud in the room gives -5 to strike with ranged weapons only. */
#define SMOKE_CLOUD_ID "rifts_smoke_cloud"
#define SMOKE_RANGED_PENALTY 5

int hold_of(object who) {
    if(!power_hold || !who) return 0;
    return (int)power_hold[who];
}

/* cleanup_legacy_mdc() calls this before its definition. */
int query_armor_fields_total(object who);

private void damage_trapped_net(object defender, int dmg) {
    object net;

    if(!defender || dmg < 1) return;
    net = defender->query_property("magic_net_obj");
    if(!net || !objectp(net)) return;
    catch(net->take_net_damage(dmg));
}

void try_entanglement_hit(object attacker, object defender, object weapon) {
    object net;

    if(!attacker || !defender || !weapon) return;
    if(!(int)weapon->query_property("entanglement")) return;
    if(defender->query_property("magic_net_obj")) return;
    if(environment(attacker) != environment(defender)) return;
    net = new("/std/obj/magic_net");
    if(!net) return;
    net->move(environment(defender));
    net->capture(defender, attacker);
}

private string id_name(object who, object viewer) {
    string n;

    if(!who) return "someone";
    if(function_exists("query_display_name", who)) {
        n = (string)who->query_display_name(viewer);
        if(n && sizeof(n)) return n;
    }
    return (string)who->query_cap_name();
}

private void tell_observers_combat(object env, object attacker, object defender,
    string msg) {
    object *obs;
    int k;
    string att_disp;
    string def_disp;
    string out;

    if(!env || !attacker || !defender) return;
    obs = all_inventory(env);
    for(k = 0; k < sizeof(obs); k++) {
        if(!obs[k] || obs[k] == attacker || obs[k] == defender) continue;
        att_disp = id_name(attacker, obs[k]);
        def_disp = id_name(defender, obs[k]);
        out = replace_string(msg, "$A", att_disp);
        out = replace_string(out, "$D", def_disp);
        tell_object(obs[k], out);
    }
}

private void tell_observers_subject(object env, object subject, object *skip,
    string msg) {
    object *obs;
    int k;
    int s;
    string shown;
    string out;

    if(!env || !subject || !msg) return;
    obs = all_inventory(env);
    for(k = 0; k < sizeof(obs); k++) {
        if(!obs[k] || obs[k] == subject) continue;
        if(skip) {
            for(s = 0; s < sizeof(skip); s++)
                if(obs[k] == skip[s]) break;
            if(s < sizeof(skip)) continue;
        }
        shown = id_name(subject, obs[k]);
        out = replace_string(msg, "$S", shown);
        tell_object(obs[k], out);
    }
}

/* ── Internal helpers ──────────────────────────────────────────────────────── */

/* PP attribute bonus to combat rolls (Palladium RPG standard). (approx) */
private int pp_combat_bonus(int pp) {
    if(pp >= 26) return 6;
    if(pp >= 21) return 5;
    if(pp >= 19) return 4;
    if(pp >= 18) return 3;
    if(pp >= 16) return 2;
    if(pp >= 13) return 1;
    return 0;
}

/* PS attribute damage bonus.  Supernatural PS doubles the raw bonus. (approx) */
private int ps_damage_bonus(int ps, int supernatural) {
    int bonus;
    if(ps >= 31) bonus = 7;
    else if(ps >= 30) bonus = 6;
    else if(ps >= 26) bonus = 5;
    else if(ps >= 21) bonus = 4;
    else if(ps >= 18) bonus = 3;
    else if(ps >= 16) bonus = 2;
    else bonus = 0;
    if(supernatural) return bonus * 2;
    return bonus;
}

/* APM base by OCC combat category. */
private int occ_base_apm(string occ) {
    if(!occ || occ == "") return 2;
    switch(occ) {
    /* Martial arts / peak combatants (approx) */
    case "cyber-knight":
    case "crazy":
    case "juicer":
    case "ninja juicer":
    case "delphi juicer":
    case "hyperion juicer":
    case "tattooed man":
    case "tattoo warrior":
        return 6; /* approx */

    /* Assassin / specialist (approx) */
    case "master assassin":
    case "city rat":
    case "forger":
    case "freelance spy":
    case "professional thief":
    case "smuggler":
    case "iss peacekeeper":
    case "iss specter":
        return 5; /* approx */

    /* Military / soldier (approx) */
    case "headhunter":
    case "bounty hunter":
    case "cs grunt":
    case "cs dead boy":
    case "cs ranger":
    case "cs military specialist":
    case "cs samas rpa pilot":
    case "cs technical officer":
    case "merc soldier":
    case "special forces (merc)":
    case "tribal warrior":
    case "wilderness scout":
    case "borg":
    case "glitter boy pilot":
    case "robot pilot":
    case "ntset protector":
    case "knight (europe)":
    case "royal knight":
    case "pirate (s.a.)":
    case "sailor (s.a.)":
        return 4; /* approx */

    /* Magic users (approx) */
    case "ley line walker":
    case "mystic":
    case "shifter":
    case "shaman":
    case "techno-wizard":
    case "ley line rifter":
    case "air warlock":
    case "nega-psychic":
        return 3; /* approx */

    /* Civilian / generalist (approx) */
    default:
        return 2; /* approx */
    }
}

/* Roll Rifts weapon damage from weapon properties (damage_num d damage_sides + damage_bonus).
   Returns 0 if no Rifts weapon is wielded or ranged weapon is out of ammo. */
private int roll_rifts_weapon_damage(object attacker) {
    object *wielded;
    object weap;
    int i, num, sides, bonus, damage, j;
    int ammo;

    wielded = (object *)attacker->query_wielded();
    if(!wielded || !sizeof(wielded)) return 0;
    for(i = 0; i < sizeof(wielded); i++) {
        weap = wielded[i];
        if(!weap) continue;

        /* Ranged weapon: check and consume one shot per attack action. */
        if((int)weap->query_property("ranged")) {
            ammo = (int)weap->query_property("current_ammo");
            if(ammo <= 0) {
                message("my_combat",
                    "Your " + (string)weap->query_short() +
                    " clicks empty. Type 'reload <weapon>' to reload.",
                    attacker);
                return 0;
            }
            weap->set_property("current_ammo", ammo - 1);
        }

        num   = (int)weap->query_property("damage_num");
        sides = (int)weap->query_property("damage_sides");
        if(num > 0 && sides > 0) {
            damage = 0;
            for(j = 0; j < num; j++) damage += random(sides) + 1;
            bonus = (int)weap->query_property("damage_bonus");
            damage += bonus;
            return damage > 0 ? damage : 1;
        }
    }
    return 0;
}

/* ── Armor state API (public: used by autosave, eq, examine, repair) ───────
   Capacity properties on an armor object:
     armor_mdc / armor_sdc                  maximum capacity
     current_armor_mdc / current_armor_sdc  current capacity; 0 with no
                                            armor_broken flag = never set yet
     armor_broken                           1 = ruined: absorbs nothing,
                                            never refills until repaired
     armor_orig_name / armor_orig_short     pre-ruin labels (set on break)
   Only body armor (type body armour / armour / jacket) absorbs general
   body hits. Helmets, shields, clothing and accessories never do. */

int is_body_armor(object ob) {
    string type;

    if(!ob || !(int)ob->is_armour()) return 0;
    type = lower_case((string)ob->query_type() || "");
    return (type == "body armour" || type == "armour" || type == "jacket");
}

int armor_is_broken(object ob) {
    return ob ? (int)ob->query_property("armor_broken") : 0;
}

/* "mdc" or "sdc" for armor with a capacity field, else "". */
string armor_unit(object ob) {
    if(!ob) return "";
    if((int)ob->query_property("armor_mdc") > 0) return "mdc";
    if((int)ob->query_property("armor_sdc") > 0) return "sdc";
    return "";
}

int armor_max(object ob) {
    string u;
    u = armor_unit(ob);
    if(u == "") return 0;
    return (int)ob->query_property("armor_" + u);
}

/* Real current capacity. Broken = 0. Unset (0, not broken) = max. */
int armor_current(object ob) {
    string u;
    int cur;

    u = armor_unit(ob);
    if(u == "") return 0;
    if(armor_is_broken(ob)) return 0;
    cur = (int)ob->query_property("current_armor_" + u);
    if(cur <= 0) cur = armor_max(ob);
    return cur;
}

/* Apply the "ruined" name and short. Safe to call repeatedly (used again
   by autosave on reload, since names come back from the item file). */
void label_ruined(object ob) {
    string nm, sh;
    string *ids;

    if(!ob) return;
    nm = (string)ob->query_property("armor_orig_name");
    sh = (string)ob->query_property("armor_orig_short");
    if(!nm || !sizeof(nm)) {
        nm = (string)ob->query_name();
        if(nm && strsrch(nm, "ruined ") == 0) nm = nm[7..];
        ob->set_property("armor_orig_name", nm);
    }
    if(!sh || !sizeof(sh)) {
        sh = (string)ob->query_short();
        if(sh && sizeof(sh) > 7 && sh[<7..] == " (worn)") sh = sh[0..<8];
        if(!sh || !sizeof(sh)) sh = nm;
        ob->set_property("armor_orig_short", sh);
    }
    if(strsrch(sh, "a ") == 0) sh = sh[2..];
    else if(strsrch(sh, "an ") == 0) sh = sh[3..];
    ob->set_name("ruined " + nm);
    ob->set_short("a ruined " + sh);
    ids = (string *)ob->query_id();
    if(!ids) ids = ({});
    if(member_array("ruined armor", ids) == -1)
        ob->set_id(ids + ({ "ruined armor", "ruined " + nm }));
}

/* Mark armor ruined. It stays worn but absorbs nothing. */
void break_armor(object armor, object wearer) {
    string nm;

    if(!armor) return;
    nm = (string)armor->query_property("armor_orig_name");
    if(!nm || !sizeof(nm)) nm = (string)armor->query_name();
    if(armor_unit(armor) != "")
        armor->set_property("current_armor_" + armor_unit(armor), 0);
    armor->set_property("armor_broken", 1);
    label_ruined(armor);
    if(wearer && objectp(wearer)) {
        message("my_combat", "Your " + nm +
            " is ruined and no longer protects you.", wearer);
        tell_observers_subject(environment(wearer), wearer, ({ wearer }),
            "$S's armor is ruined!\n");
    }
}

/* Restore full capacity and original labels. Returns 0 for anything that
   is not armor with a capacity field (nothing to restore). */
int repair_armor(object ob) {
    string u, nm, sh;

    if(!ob || !(int)ob->is_armour()) return 0;
    u = armor_unit(ob);
    if(u == "") return 0;
    ob->set_property("current_armor_" + u, armor_max(ob));
    if(armor_is_broken(ob)) {
        ob->remove_property("armor_broken");
        nm = (string)ob->query_property("armor_orig_name");
        sh = (string)ob->query_property("armor_orig_short");
        if(nm && sizeof(nm)) ob->set_name(nm);
        if(sh && sizeof(sh)) ob->set_short(sh);
        ob->set_id((string *)ob->query_id() -
            ({ "ruined armor", "ruined " + nm }));
        ob->remove_property("armor_orig_name");
        ob->remove_property("armor_orig_short");
    }
    return 1;
}

/* True for anything that is not capacity armor, or capacity armor that is
   undamaged and not ruined. Used by paths that rebuild an item from its
   file (shop stalls), so they never turn damaged armor back into new. */
int armor_is_pristine(object ob) {
    if(!ob || armor_unit(ob) == "") return 1;
    if(armor_is_broken(ob)) return 0;
    return armor_current(ob) >= armor_max(ob);
}

/* One-time cleanup of MDC left over by the pre-2026-11-16 spell shields
   (Armor of Ithan, Energy Field, Invincible Armor), which raised MDC but
   never max_MDC; logging out mid-spell saved the bonus. Since then nothing
   in the lib raises MDC above max_MDC without raising max_MDC too (heals
   cap at max; bionics, advancement and admin tools set both). So at login,
   with no protective field active, only the part of MDC ABOVE max_MDC is
   reliably residue. Residue already worn down below max cannot be told
   apart from real MDC and is left alone. Racial, cybernetic and permanent
   MDC all live under max_MDC and are never touched.
   Runs once per character (env legacy_mdc_checked). Returns amount removed. */
int cleanup_legacy_mdc(object who) {
    int mdc, mx, extra;

    if(!who || !userp(who)) return 0;
    if((string)who->getenv("legacy_mdc_checked") == "1") return 0;
    who->setenv("legacy_mdc_checked", "1");
    if(query_armor_fields_total(who) > 0) return 0;
    mdc = (int)who->query_stats("MDC");
    mx  = (int)who->query_stats("max_MDC");
    if(mx <= 0 || mdc <= mx) return 0;
    extra = mdc - mx;
    who->set_stats("MDC", mx);
    log_file("armor_legacy_mdc", sprintf("%s %s: MDC %d (max %d), removed %d "
        "legacy spell-shield MDC, now %d\n", ctime(time()),
        (string)who->query_name(), mdc, mx, extra, mx));
    return extra;
}

/* The worn, unbroken body armor that absorbs general hits.
   type is "mdc_armor" or "sdc_armor". Rule: among worn, unbroken body
   armor with that flag, the one with the highest maximum capacity (the
   outer layer, e.g. a suit over a jacket); ties keep inventory order. */
private object find_body_armor(object who, string type) {
    object *inv;
    object best;
    int i, best_max, m;

    if(!who) return 0;
    inv = all_inventory(who);
    best = 0;
    best_max = -1;
    for(i = 0; i < sizeof(inv); i++) {
        if(!inv[i] || !(int)inv[i]->query_property(type)) continue;
        if(inv[i]->query_worn() != who) continue;
        if(!is_body_armor(inv[i]) || armor_is_broken(inv[i])) continue;
        m = armor_max(inv[i]);
        if(m > best_max) { best = inv[i]; best_max = m; }
    }
    return best;
}

/* Drain up to dmg from one armor piece. Returns the amount absorbed.
   Breaks the armor (stays worn) when it reaches 0. */
private int armor_soak(object armor, object wearer, int dmg) {
    string u, label;
    int cur, mx, took;

    u = armor_unit(armor);
    if(u == "" || dmg <= 0) return 0;
    cur = armor_current(armor);
    mx  = armor_max(armor);
    took = (dmg <= cur) ? dmg : cur;
    cur -= took;
    label = (string)armor->query_name();
    armor->set_property("current_armor_" + u, cur);
    /* combatfeel-20261210 (owner 2026-12-10): no numbers in combat text. A line only when the armor passes
       three quarters, half and a quarter of its capacity; eq, examine and score show the numbers. */
    if(mx > 0 && cur > 0) {
        if(cur * 4 <= mx && (cur + took) * 4 > mx)
            message("my_combat", "Your " + label + " is close to falling apart.", wearer);
        else if(cur * 2 <= mx && (cur + took) * 2 > mx)
            message("my_combat", "Your " + label + " is badly battered.", wearer);
        else if(cur * 4 <= mx * 3 && (cur + took) * 4 > mx * 3)
            message("my_combat", "Your " + label + " is showing damage.", wearer);
    }
    if(cur <= 0) break_armor(armor, wearer);
    return took;
}

private void say_carry_through(object who, int amount, int md) {
    if(amount <= 0 || !who) return;
    message("my_combat", "Part of the blow gets through your armor.", who);   /* combatfeel-20261210: no numbers */
}

/* mdweapons-20261130 (owner 2026-11-30: show both numbers): the Mega-Damage that reached an S.D.C. body and what
   it did there, "3 MD (300 S.D.C.)", plus the P.S. bonus when there is one. attacker may be 0 (a vehicle weapon). */
/* combatfeel-20261210 (owner 2026-12-10): combat text has no numbers (score and 'prompt rifts' show them), so this
   says nothing now; the hit verb, the spell's own text or the vehicle weapon's text tells what happened. */
private void say_md_to_body(object attacker, object defender, int md, int bonus) {
    return;
}

/* SDC body damage: SDC first, then rifts_hp. */
private void hit_sdc_body(object who, int dmg) {
    int sdc, hp;

    if(dmg <= 0) return;
    sdc = (int)who->query_stats("SDC");
    if(sdc > 0) {
        if(dmg <= sdc) { who->set_stats("SDC", sdc - dmg); return; }
        who->set_stats("SDC", 0);
        dmg -= sdc;
    }
    hp = (int)who->query_stats("rifts_hp");
    who->set_stats("rifts_hp", hp - dmg);
}

/* ── Temporary protective fields (tattoo and spell armor) ────────────────
   Stored in the static "armor_fields" property, so they never persist
   across logout. Each entry: key -> ({ remaining, expire_time, label }).
   They absorb damage before worn armor, for MDC and SDC characters alike,
   and never change the character's MDC/SDC/HP stats. */

void add_armor_field(object who, string key, int amount, int duration,
                     string label) {
    mapping f;

    if(!who || !key || amount <= 0) return;
    f = (mapping)who->query_property("armor_fields");
    if(!mapp(f)) f = ([]);
    f[key] = ({ amount, time() + (duration > 0 ? duration : 300),
                label ? label : "protective field" });
    who->set_property("armor_fields", f);
}

/* Remove a field; returns what was left of it. */
int remove_armor_field(object who, string key) {
    mapping f;
    int left;

    if(!who || !key) return 0;
    f = (mapping)who->query_property("armor_fields");
    if(!mapp(f) || !pointerp(f[key])) return 0;
    left = (int)f[key][0];
    map_delete(f, key);
    who->set_property("armor_fields", f);
    return left;
}

int query_armor_fields_total(object who) {
    mapping f;
    string *k;
    int i, tot;

    if(!who) return 0;
    f = (mapping)who->query_property("armor_fields");
    if(!mapp(f)) return 0;
    k = keys(f);
    tot = 0;
    for(i = 0; i < sizeof(k); i++)
        if(pointerp(f[k[i]]) && f[k[i]][1] > time()) tot += f[k[i]][0];
    return tot;
}

/* Fields first, then (for mega-damage attacks only) a carried armor
   talisman. Returns the damage left over. */
private int absorb_protection(object who, int dmg, int md_attack) {
    mapping f;
    string *k;
    object *inv;
    int i, took, left, now;

    if(!who || dmg <= 0) return dmg;
    now = time();
    f = (mapping)who->query_property("armor_fields");
    if(mapp(f) && sizeof(f)) {
        k = sort_array(keys(f), 1);
        for(i = 0; i < sizeof(k) && dmg > 0; i++) {
            if(!pointerp(f[k[i]])) { map_delete(f, k[i]); continue; }
            if(f[k[i]][1] <= now) { map_delete(f, k[i]); continue; }
            left = (int)f[k[i]][0];
            if(left <= 0) continue;
            took = (dmg <= left) ? dmg : left;
            left -= took;
            dmg  -= took;
            f[k[i]][0] = left;
            message("my_combat", "Your " + f[k[i]][2] + " absorbs " +
                took + " damage. (" + left + " left)", who);
            if(left <= 0)
                message("my_combat", "Your " + f[k[i]][2] +
                    " is exhausted.", who);
        }
        who->set_property("armor_fields", f);
    }
    if(dmg > 0 && md_attack) {
        inv = all_inventory(who);
        for(i = 0; i < sizeof(inv) && dmg > 0; i++) {
            if(!inv[i] || !(int)inv[i]->query_property("is_talisman")) continue;
            took = 0;
            catch(took = (int)inv[i]->absorb_damage(who, dmg));
            if(took > 0) dmg -= took;
        }
    }
    return dmg < 0 ? 0 : dmg;
}

/* ── Public: APM and round tracking ───────────────────────────────────────── */

/* Returns attacks per melee round for a player. */
/* Base from OCC, +PP bonus, +level bonus from rifts_apm_bonus property. */
/* rifts_apm_bonus is incremented by _advance.c at levels 3/6/9/12/15. */
private int base_apm(object player) {
    string occ, race;
    int pp, apm, pp_bonus, level_bonus;
    int lvl;

    if(!player) return 2;
    race = (string)player->query_race();
    if(!(int)RIFTS_D->is_rifts_race(race)) return 2;

    occ         = (string)player->getenv("rifts_occ");
    pp          = (int)player->query_stats("PP");
    /* defects-20261129 design 2 (owner approved 2026-11-29): a player's extra
       attacks come from the level (one at each of 3, 6, 9, 12 and 15, the
       levels cmds/mortal/_advance.c awards them at), so they survive logout
       and a level lost on death loses its attack.  NPCs keep the property
       (normally unset), so their attacks do not change. */
    if((int)player->is_player()) {
        lvl = (int)player->query_level();
        level_bonus = (lvl >= 3) + (lvl >= 6) + (lvl >= 9) + (lvl >= 12) + (lvl >= 15);
    } else
        level_bonus = (int)player->query_property("rifts_apm_bonus");

    /* Godling: base APM 4, +1 at PP 16-20, +2 at PP 21+. */
    if(lower_case(race) == "godling") {
        apm = 4;
        if(pp >= 21) pp_bonus = 2;
        else if(pp >= 16) pp_bonus = 1;
        else pp_bonus = 0;
        return apm + pp_bonus + level_bonus;
    }

    if(!occ || occ == "" || occ == "none") {
        if(!interactive(player)) {
            lvl = (int)player->query_level();
            if(lvl >= 12) return 4 + level_bonus;
            if(lvl >= 8) return 3 + level_bonus;
            return 2 + level_bonus;
        }
    }

    apm = occ_base_apm(occ);

    if(pp >= 18) pp_bonus = 2;
    else if(pp >= 16) pp_bonus = 1;
    else pp_bonus = 0;

    return apm + pp_bonus + level_bonus;
}

/* guidespells1-20261210 (owner 2026-12-10, Q12; delegated default): spell effects on combat. The property "spell_mods"
   holds key -> ({ strike, parry, dodge, halve_attacks, ends_at }); every entry still running adds up. Set and ended
   by daemon/rifts_spells_d.c (befuddle, heavy breathing, blind, float in air, superhuman speed, paralysis: lesser).
   Properties are not saved, so nothing outlives a logout. which: 0 strike, 1 parry, 2 dodge, 3 halve attacks. */
int spell_mod(object who, int which) {
    mapping m;
    mixed *e;
    string *k;
    int i, n, now;

    if(!who) return 0;
    m = (mapping)who->query_property("spell_mods");
    if(!mapp(m) || !sizeof(m)) return 0;
    now = time();
    k = keys(m);
    n = 0;
    for(i = 0; i < sizeof(k); i++) {
        e = m[k[i]];
        if(!pointerp(e) || sizeof(e) < 5 || e[4] <= now) continue;
        if(which == 3) { if(e[3]) return 1; continue; }
        n += e[which];
    }
    return n;
}

/* Attacks per melee, halved (at least 1) while a spell such as befuddle says so (guide: reduced by one-half). */
int query_apm(object player) {
    int apm;

    apm = base_apm(player);
    if(spell_mod(player, 3)) { apm = apm / 2; if(apm < 1) apm = 1; }
    return apm;
}

/* Public alias used by the combat hook. */
int query_total_apm(object player) { return query_apm(player); }

/* combatfeel-20261210 (owner 2026-12-10): the current combat turn of who, started when the last one is over.
   A new turn gives query_apm() attacks, less what spells and powers took in advance. */
private mixed *turn_of(object who) {
    mixed *data;
    int now, n;

    if(!rifts_round_data) rifts_round_data = ([]);
    if(!power_hold) power_hold = ([]);
    now = time();
    data = rifts_round_data[who];
    if(!data || (now - data[1]) >= COMBAT_TURN) {
        n = query_apm(who) - (int)power_hold[who];
        if(n < 0) { power_hold[who] = -n; n = 0; }
        else map_delete(power_hold, who);
        data = ({ n, now });
        rifts_round_data[who] = data;
    }
    return data;
}

/* 1 when who still has an attack this combat turn. */
int can_do_attack(object attacker) {
    if(!attacker || !objectp(attacker)) return 0;
    return ((mixed *)turn_of(attacker))[0] > 0;
}

/* combatfeel-20261210: every attack left this turn, all at once (std/living/combat.c execute_attack). */
int take_turn_attacks(object who) {
    mixed *data;
    int n;

    if(!who || !objectp(who)) return 0;
    data = turn_of(who);
    n = data[0];
    data[0] = 0;
    return n;
}

/* combatfeel-20261210: a combatant that is not a Rifts race makes its old attack once per combat turn. */
int legacy_turn(object who) {
    mixed *data;

    if(!who || !objectp(who)) return 0;
    data = turn_of(who);
    if(data[0] <= 0) return 0;
    data[0] = 0;
    return 1;
}

/* A spell, psionic power, throw or flee in combat takes one attack: one left this turn, else one from the next turn.
   Returns 0, with nothing spent, when a whole turn of attacks is already owed. */
int use_power_action(object who) {
    mixed *data;

    if(!who || !objectp(who)) return 0;
    data = turn_of(who);
    if(data[0] > 0) { data[0]--; return 1; }
    if((int)power_hold[who] >= query_apm(who)) return 0;
    power_hold[who] = (int)power_hold[who] + 1;
    return 1;
}

/* combatfeel-20261210: seconds until who may cast another spell in combat (guide: two low level spells per melee),
   0 when one may be cast now. */
int spell_wait(object who) {
    int *t, *keep;
    int i, now;

    if(!who || !spell_times) return 0;
    now = time();
    t = spell_times[who];
    if(!t) return 0;
    keep = ({});
    for(i = 0; i < sizeof(t); i++)
        if(t[i] > now - ROUND_DURATION) keep += ({ t[i] });
    if(sizeof(keep)) spell_times[who] = keep;
    else map_delete(spell_times, who);
    if(sizeof(keep) < SPELLS_PER_MELEE) return 0;
    i = keep[0] + ROUND_DURATION - now;
    return i < 1 ? 1 : i;
}

/* A spell cast in combat: the attack it takes and its place among this melee's spells. Returns 1 when cast;
   0 when a whole turn of attacks is already owed; -N to wait N seconds for the next spell. Nothing is spent
   unless it returns 1. */
int use_spell_action(object who) {
    int w;

    if(!who || !objectp(who)) return 0;
    if((w = spell_wait(who)) > 0) return -w;
    if(!use_power_action(who)) return 0;
    if(!spell_times) spell_times = ([]);
    spell_times[who] = (spell_times[who] || ({})) + ({ time() });
    return 1;
}

/* Kept for std/monster.c: combat turns are driven by each combatant's own heart beat, never by a round block. */
int npc_round_active(object npc) { return 0; }

/* Deduct one attack from the current combat turn. */
void use_rifts_attack(object combatant) {
    mixed *data;

    if(!combatant || !objectp(combatant)) return;
    data = turn_of(combatant);
    if(data[0] > 0) data[0]--;
}

/* Clean up destructed-object keys (call periodically if needed). */
void clean_round_data() {
    mixed *keys_arr;
    int i;
    if(!rifts_round_data) return;
    keys_arr = keys(rifts_round_data);
    for(i = 0; i < sizeof(keys_arr); i++) {
        if(!objectp(keys_arr[i]))
            map_delete(rifts_round_data, keys_arr[i]);
    }
    if(power_hold) {
        keys_arr = keys(power_hold);
        for(i = 0; i < sizeof(keys_arr); i++)
            if(!objectp(keys_arr[i])) map_delete(power_hold, keys_arr[i]);
    }
}

/* ── Public: Combat stat queries ───────────────────────────────────────────── */

/* PP bonus to initiative roll (1d20 + this bonus at start of each round). */
int query_initiative_bonus(object player) {
    int pp;
    int bonus;
    mapping addmods;

    if(!player) return 0;
    pp      = (int)player->query_stats("PP");
    bonus   = pp_combat_bonus(pp);
    addmods = (mapping)ADDICTION_D->query_combat_modifiers(player);
    bonus  += (int)addmods["initiative"];
    return bonus;
}

/* Strike bonus  -  PP plus level-based combat training. (approx) */
/* Position modifier: +2 strike if offensive, +2 dodge/parry if defensive. */
private int position_strike_mod(object player) {
    string pos;
    pos = (string)player->query_property("combat_stance");
    if(!pos) return 0;
    if(pos == "offensive") return 2;
    if(pos == "defensive") return -2;
    return 0;
}

private int position_defense_mod(object player) {
    string pos;
    pos = (string)player->query_property("combat_stance");
    if(!pos) return 0;
    if(pos == "defensive") return 2;
    if(pos == "offensive") return -2;
    return 0;
}

/* ---- Weapon proficiency (W.P.) strike bonus ---------------------------- */
/* A character who knows the W.P. that matches a wielded weapon gets +1 to  */
/* strike at each level in WP_STRIKE_LEVELS. Without a matching W.P. there  */
/* is no bonus and no penalty. Palladium-style schedule chosen by the owner */
/* 2026-11-19; the exact levels are to be confirmed against the rulebook.   */
/* Generic grants such as "wp two ancient" are placeholders for a choice    */
/* and match no weapon. A weapon can name its W.P. with                     */
/* set_property("wp", "wp energy rifle"); otherwise it is classified from   */
/* its type, name and ammo below.                                           */
#define WP_STRIKE_LEVELS ({ 1, 3, 6, 9, 12, 15 })

/* Every stored skill key that counts as the given W.P. category. */
string *query_wp_keys(string cat) {
    if(!cat || !sizeof(cat)) return ({});
    switch(cat) {
    case "wp sword":
        return ({ "wp sword", "wp vibro-blade", "wp vibroblade" });
    case "wp rifle":
        return ({ "wp rifle", "wp shotgun", "wp rifle or shotgun" });
    case "wp heavy weapons":
        return ({ "wp heavy weapons", "wp heavy md weapons",
                  "wp heavy military weapons" });
    case "wp automatic pistol":
        return ({ "wp automatic pistol", "wp auto pistol" });
    case "wp submachine gun":
        return ({ "wp submachine gun", "wp sub-machinegun" });
    }
    return ({ cat });
}

/* The W.P. category a weapon belongs to, or 0 when no W.P. applies. */
string query_weapon_wp(object weapon) {
    string wp, type, name, ammo;

    if(!weapon) return 0;
    wp = (string)weapon->query_property("wp");
    if(stringp(wp) && sizeof(wp)) return lower_case(wp);
    type = lower_case((string)weapon->query_type() || "");
    name = lower_case((string)weapon->query_name() || "");
    ammo = lower_case((string)weapon->query_property("ammo_type") || "");
    switch(type) {
    case "knife":
        return "wp knife";
    case "blade":
        if(strsrch(name, "knife") != -1 || strsrch(name, "dagger") != -1)
            return "wp knife";
        if(strsrch(name, "axe") != -1) return 0;
        return "wp sword";
    case "club":
    case "blunt":
        return "wp blunt";
    case "polearm":
        return "wp spear";
    case "staff":
        return "wp staff";
    case "heavy":
        return "wp heavy weapons";
    case "bow":
        return "wp archery";
    case "projectile":
    case "ranged":
        if(strsrch(name, "net") != -1) return 0;
        if(strsrch(name, "rail") != -1) return "wp heavy weapons";
        if(ammo == "e_clip" || strsrch(name, "laser") != -1 ||
           strsrch(name, "plasma") != -1 || strsrch(name, "ion ") != -1 ||
           strsrch(name, "particle") != -1 || strsrch(name, "pulse") != -1) {
            if(strsrch(name, "pistol") != -1) return "wp energy pistol";
            return "wp energy rifle";
        }
        if(strsrch(name, "revolver") != -1) return "wp revolver";
        if(strsrch(name, "submachine") != -1 || strsrch(name, "smg") != -1)
            return "wp submachine gun";
        if(strsrch(name, "pistol") != -1) return "wp automatic pistol";
        return "wp rifle";
    case "":
        if(strsrch(name, "bow") != -1) return "wp archery";
        return 0;
    }
    return 0;
}

/* Number of WP_STRIKE_LEVELS steps reached at this level. */
int query_wp_level_bonus(int level) {
    int *steps;
    int i, bonus;

    steps = WP_STRIKE_LEVELS;
    bonus = 0;
    for(i = 0; i < sizeof(steps); i++)
        if(level >= steps[i]) bonus++;
    return bonus;
}

int query_has_wp(object player, string cat) {
    string *keys;
    int i;

    if(!player || !cat) return 0;
    keys = query_wp_keys(cat);
    for(i = 0; i < sizeof(keys); i++)
        if((int)player->query_skill(keys[i]) > 0) return 1;
    return 0;
}

/* Best W.P. strike bonus over the weapons currently wielded. */
int query_wp_strike_bonus(object player) {
    object *weapons;
    string cat;
    int i, best, b;

    if(!player) return 0;
    weapons = (object *)player->query_wielded();
    if(!pointerp(weapons)) return 0;
    weapons = distinct_array(weapons);
    best = 0;
    for(i = 0; i < sizeof(weapons); i++) {
        if(!weapons[i]) continue;
        cat = query_weapon_wp(weapons[i]);
        if(!cat || !query_has_wp(player, cat)) continue;
        b = query_wp_level_bonus((int)player->query_level());
        if(b > best) best = b;
    }
    return best;
}

/* "wp energy rifle" -> "Energy Rifle" */
private string wp_title(string cat) {
    string *words;
    int i;

    words = explode(cat[3..], " ");
    for(i = 0; i < sizeof(words); i++) words[i] = capitalize(words[i]);
    return implode(words, " ");
}

/* "a CP-40 pulse laser rifle" -> "CP-40 pulse laser rifle" */
private string wp_label(object weapon) {
    string sh;
    int i;

    sh = (string)weapon->query_short();
    if(!stringp(sh) || !sizeof(sh)) sh = (string)weapon->query_name();
    if(!stringp(sh) || !sizeof(sh)) return "Weapon";
    i = strsrch(sh, " (wielded");
    if(i > 0) sh = sh[0..i-1];
    if(sizeof(sh) > 2 && lower_case(sh[0..1]) == "a ") sh = sh[2..];
    else if(sizeof(sh) > 3 && lower_case(sh[0..2]) == "an ") sh = sh[3..];
    else if(sizeof(sh) > 4 && lower_case(sh[0..3]) == "the ") sh = sh[4..];
    return capitalize(sh);
}

/* One line per wielded weapon for the combat command, e.g.              */
/* "CP-40 laser rifle: W.P. Energy Rifle, +1 strike". Empty if unarmed. */
string *query_wp_summary(object player) {
    object *weapons;
    string *out;
    string cat, label;
    int i;

    out = ({});
    if(!player) return out;
    weapons = (object *)player->query_wielded();
    if(!pointerp(weapons)) return out;
    weapons = distinct_array(weapons);
    for(i = 0; i < sizeof(weapons); i++) {
        if(!weapons[i]) continue;
        cat = query_weapon_wp(weapons[i]);
        label = wp_label(weapons[i]);
        if(!cat) {
            out += ({ label + ": no W.P. applies" });
            continue;
        }
        if(query_has_wp(player, cat))
            out += ({ label + ": W.P. " + wp_title(cat) + ", +" +
                      query_wp_level_bonus((int)player->query_level()) + " strike" });
        else
            out += ({ label + ": needs W.P. " + wp_title(cat) + " (no bonus)" });
    }
    return out;
}

/* fixes-20261201 (owner decision N6, 2026-12-01): a wielded weapon's own bonus_strike or bonus_parry property (the
   Sword of Atlantis: +3 strike, +2 parry) adds to the wielder's bonus. Summed over every wielded weapon. */
int query_weapon_prop_bonus(object player, string prop) {
    object *w;
    int i, n;

    if(!player) return 0;
    w = (object *)player->query_wielded();
    n = 0;
    if(w)
        for(i = 0; i < sizeof(w); i++)
            if(w[i]) n += (int)w[i]->query_property(prop);
    return n;
}

int query_strike_bonus(object player) {
    int pp, level, bonus;
    string occ;
    mapping addmods;

    if(!player) return 0;
    pp    = (int)player->query_stats("PP");
    level = (int)player->query_level();
    occ   = (string)player->getenv("rifts_occ");
    bonus = pp_combat_bonus(pp);

    switch(occ_base_apm(occ)) {
    case 6: bonus += level / 2; break;
    case 5: bonus += level / 3; break;
    case 4: bonus += level / 3; break;
    case 3: bonus += level / 4; break;
    default: bonus += level / 5; break;
    }
    bonus  += position_strike_mod(player);
    bonus  += query_wp_strike_bonus(player);
    bonus  += query_weapon_prop_bonus(player, "bonus_strike");
    addmods = (mapping)ADDICTION_D->query_combat_modifiers(player);
    bonus  += (int)addmods["strike"];
    bonus  += spell_mod(player, 0);          /* guidespells1-20261210 */
    return bonus;
}

/* Parry bonus  -  PP plus level-based training. */
int query_parry_bonus(object player) {
    int pp, level, bonus;
    string occ;
    mapping addmods;

    if(!player) return 0;
    pp    = (int)player->query_stats("PP");
    level = (int)player->query_level();
    occ   = (string)player->getenv("rifts_occ");
    bonus = pp_combat_bonus(pp);

    switch(occ_base_apm(occ)) {
    case 6: bonus += level / 2; break;
    case 5: bonus += level / 3; break;
    case 4: bonus += level / 3; break;
    case 3: bonus += level / 4; break;
    default: bonus += level / 5; break;
    }
    bonus  += position_defense_mod(player);
    bonus  += query_weapon_prop_bonus(player, "bonus_parry");
    addmods = (mapping)ADDICTION_D->query_combat_modifiers(player);
    bonus  += (int)addmods["parry"];
    bonus  += spell_mod(player, 1);          /* guidespells1-20261210 */
    return bonus;
}

/* Dodge bonus  -  same scale as parry. */
int query_dodge_bonus(object player) {
    /* guidespells1-20261210: the same scale as parry, with the spell dodge modifier in place of the spell parry one */
    return query_parry_bonus(player) - spell_mod(player, 1) + spell_mod(player, 2);
}

/* Damage bonus from PS.  Supernatural PS races double the raw bonus. */
int query_damage_bonus(object player) {
    int ps, supernatural;
    string race;
    string *flags;

    if(!player) return 0;
    ps   = (int)player->query_stats("PS");
    race = (string)player->query_race();

    flags = (string *)RIFTS_D->query_race_flags(race);
    supernatural = (flags && member_array("supernatural_ps", flags) != -1);

    return ps_damage_bonus(ps, supernatural);
}

/* ── Public: Weapon and MDC checks ────────────────────────────────────────── */

/* Returns 1 if the weapon object is MDC-capable. */
int is_mdc_weapon(object weapon) {
    return (int)RIFTS_D->is_mdc_weapon(weapon);
}

/* sdcmdc-20261207 (owner 2026-12-07, N1 Q4: follow the tabletop as closely as a MUD can): an M.D.C. being is an
   M.D.C. race or an NPC with the mdc_creature property. One test for melee, ranged, spells and powers. */
int is_mdc_being(object who) {
    if(!who) return 0;
    if((int)RIFTS_D->is_mdc_race((string)who->query_race())) return 1;
    return (int)who->query_property("mdc_creature") ? 1 : 0;
}

/* combatfeel-20261210 (owner 2026-12-10): replaces the sdcmdc-20261207 Q6 wording. Combat text has no numbers;
   score and 'prompt rifts' show them. md 0: nothing converts (under 100 S.D.C.), the attack bounces; md 1 or more:
   the converted Mega-Damage, told with the hit verb. */
private int send_mdc_hit_messages(object attacker, object defender, int damage);
private void say_sdc_on_mdc(object attacker, object defender, int md) {
    if(!attacker || !defender) return;
    if(md <= 0) {
        message("my_combat", "Your attack bounces harmlessly off " + id_name(defender, attacker) + ".", attacker);
        message("my_combat", id_name(attacker, defender) + "'s attack bounces harmlessly off you.", defender);
        tell_observers_combat(environment(attacker), attacker, defender,
            "$A's attack bounces harmlessly off $D.\n");
        return;
    }
    send_mdc_hit_messages(attacker, defender, md);
}

/* Returns 1 if the attacker can damage the defender. */
/* SDC attackers cannot harm MDC beings. */
int can_damage(object attacker, object defender) {
    string def_race;
    object *wielded;
    int i;

    if(!attacker || !defender) return 1;

    def_race = (string)defender->query_race();
    if(!(int)RIFTS_D->is_mdc_race(def_race)) return 1;

    /* Check worn MDC armor on attacker's hands; built-in MDC counts */
    if((int)defender->query_property("built_in_mdc")) return 1;

    wielded = (object *)attacker->query_wielded();
    if(wielded && sizeof(wielded)) {
        for(i = 0; i < sizeof(wielded); i++) {
            if(is_mdc_weapon(wielded[i])) return 1;
        }
    }
    /* Bare hands of MDC beings can still harm each other (approx) */
    if((int)RIFTS_D->is_mdc_race((string)attacker->query_race())) return 1;
    return 0;
}

/* ── Public: Attack flavor messages ───────────────────────────────────────── */

/* combatfeel-20261210 (owner 2026-12-10): how hard one hit was, as a share (percent, at least 1 for any damage) of
   the target's whole pool: M.D.C. for an M.D.C. being, else S.D.C. plus hit points. amount is in the pool's own
   units (M.D. for an M.D.C. being, S.D.C. otherwise). */
int hit_pct(object defender, int amount) {
    int mx;

    if(!defender || amount <= 0) return 0;
    if(is_mdc_being(defender)) mx = (int)defender->query_stats("max_MDC");
    else mx = (int)defender->query_stats("max_SDC") + (int)defender->query_stats("max_rifts_hp");
    if(mx < 1) mx = 1;
    amount = amount * 100 / mx;
    return amount < 1 ? 1 : amount;
}

/* combatfeel-20261210: a hit stopped by worn armor, as a share of that armor's capacity. */
private int armor_pct(object armor, int took) {
    int mx;

    if(!armor || took <= 0) return 0;
    mx = armor_max(armor);
    if(mx < 1) mx = 1;
    took = took * 100 / mx;
    return took < 1 ? 1 : took;
}

/* The verb for a hit, by hit_pct(): third person ("Grunt smashes into you"). 0 or less: the attack bounces. */
string get_attack_message(object attacker, object defender, int pct) {
    if(pct <= 0)  return "bounces harmlessly off";
    if(pct <= 2)  return "barely grazes";
    if(pct <= 7)  return "hits";
    if(pct <= 14) return "hits hard";
    if(pct <= 29) return "smashes into";
    if(pct <= 59) return "tears into";
    return "devastates";
}

/* The same verb, second person ("You smash into the grunt"). */
string get_attack_verb_base(int pct) {
    if(pct <= 0)  return "bounce harmlessly off";
    if(pct <= 2)  return "barely graze";
    if(pct <= 7)  return "hit";
    if(pct <= 14) return "hit";
    if(pct <= 29) return "smash into";
    if(pct <= 59) return "tear into";
    return "devastate";
}

/* One line each for the attacker, the defender and the room; pct from hit_pct(). "hit hard" puts "hard" after
   the name ("You hit the grunt hard."). Returns -1: the messages are sent. */
private int send_hit_messages(object attacker, object defender, int pct) {
    string verb, base, tail;

    verb = get_attack_message(attacker, defender, pct);
    base = get_attack_verb_base(pct);
    tail = (pct > 7 && pct <= 14) ? " hard" : "";
    if(pct <= 0) {
        message("my_combat", "Your attack " + verb + " " + id_name(defender, attacker) + ".", attacker);
        message("my_combat", id_name(attacker, defender) + "'s attack " + verb + " you.", defender);
        tell_observers_combat(environment(attacker), attacker, defender, "$A's attack " + verb + " $D.\n");
        return -1;
    }
    if(tail != "") verb = "hits";
    message("my_combat", "You " + base + " " + id_name(defender, attacker) + tail + ".", attacker);
    message("my_combat", id_name(attacker, defender) + " " + verb + " you" + tail + ".", defender);
    tell_observers_combat(environment(attacker), attacker, defender, "$A " + verb + " $D" + tail + ".\n");
    return -1;
}

/* An S.D.C. target: damage is the S.D.C. (or, against armor only, the share of that armor) the hit did. */
private int send_rifts_messages(object attacker, object defender, int pct) {
    return send_hit_messages(attacker, defender, pct);
}

/* An M.D.C. target: damage is the M.D. the hit did. */
private int send_mdc_hit_messages(object attacker, object defender, int damage) {
    return send_hit_messages(attacker, defender, damage > 0 ? hit_pct(defender, damage) : 0);
}

/* combatfeel-20261210 (guide 2116, 2412): the strike roll missed (4 or less with bonuses). */
private void send_miss_messages(object attacker, object defender) {
    message("my_combat", "You miss " + id_name(defender, attacker) + ".", attacker);
    message("my_combat", id_name(attacker, defender) + " misses you.", defender);
    tell_observers_combat(environment(attacker), attacker, defender, "$A misses $D.\n");
}

/* ── Public: Autododge roll ────────────────────────────────────────────────── */

/* Roll an autododge check for the defender vs the attacker's strike. */
/* Returns 1 if the dodge succeeded, 0 if it failed. */
/* Does not consume offensive APM; autododge is a free reactive defense. */
int autododge_roll(object defender, int strike_roll) {
    int roll;

    if(!defender) return 0;

    roll = random(20) + 1 + query_dodge_bonus(defender);
    return (roll >= strike_roll);
}

/* ── Public: Apply Rifts damage chain ──────────────────────────────────────── */
/* */
/* Call this from living/combat.c instead of do_damage() for Rifts combatants. */
/* */
/* Returns: */
/* -1  : Rifts combat messages have been sent; caller should skip send_messages */
/* 0  : attack bounced/parried with no damage (messages sent) */
/* >0  : damage dealt (messages sent, caller should still skip send_messages */
/* since we already told both parties) */
/* */
/* Damage priority (Palladium rules): */
/* 1. Worn MDC armor MDC pool (if attacker has MDC weapon) */
/* 2. Worn SDC armor SDC pool (if attacker has SDC weapon) */
/* 3. Character's own SDC pool */
/* 4. Character's HP pool (rifts_hp) */
/* MDC beings without armor: MDC weapon hits MDC pool directly */
/* SDC weapon vs MDC being: 0 damage, bounce message */
/* */
/* grenades-20261208: the strike penalty a smoke cloud gives this attacker, 0 or SMOKE_RANGED_PENALTY. Only an
   attacker wielding a ranged weapon, in a room holding a smoke cloud, is penalized; melee is unchanged. */
int smoke_ranged_penalty(object attacker) {
    object env;
    object *wielded;
    int i;

    if(!attacker || !(env = environment(attacker))) return 0;
    if(!present(SMOKE_CLOUD_ID, env)) return 0;
    wielded = (object *)attacker->query_wielded();
    if(!wielded) return 0;
    for(i = 0; i < sizeof(wielded); i++)
        if(wielded[i] && (int)wielded[i]->query_property("ranged")) return SMOKE_RANGED_PENALTY;
    return 0;
}

/* crits-20261211 (guide 2182, 2254-2311): the pull/roll with punch bonus of the defender's hand to hand type.
   Basic +2 (+2 more at level 10), Expert +2, Martial Arts +3, Assassin +3 from level 3. -1: no hand to hand at all,
   so no roll with punch. The skill bonuses (boxing, wrestling, gymnastics) are not counted yet. */
int roll_punch_bonus(object who) {
    string h;
    int lvl;

    if(!who) return -1;
    h = lower_case("" + (string)who->getenv("rifts_hth"));
    if(h == "" || h == "0") return -1;
    lvl = (int)who->query_level();
    if(strsrch(h, "martial") != -1) return 3;
    if(strsrch(h, "assassin") != -1) return lvl >= 3 ? 3 : 0;
    if(strsrch(h, "expert") != -1) return 2;
    if(strsrch(h, "basic") != -1) return lvl >= 10 ? 4 : 2;
    return 0;
}

/* crits-20261211: a blunt, physical blow (bare hands, or a blunt weapon or staff); guide 2182: never energy, bullets,
   fire, blades or psionics. */
private int blunt_blow(object attacker) {
    object *w;
    string wp;

    w = (object *)attacker->query_wielded();
    if(!w || !sizeof(w) || !w[0]) return 1;
    if((int)RIFTS_D->is_mdc_weapon(w[0]) && (int)w[0]->query_property("energy_weapon")) return 0;
    wp = query_weapon_wp(w[0]);
    return wp == "wp blunt" || wp == "wp staff";
}

int apply_rifts_damage(object attacker, object defender, int raw_damage) {
    int damage, strike, parry, is_mdc_def, is_mdc_atk, actual;
    int base, bonus;
    int overflow;
    object armor;
    string def_race, att_race;
    int cur_mdc, cur_sdc, cur_hp;
    object *wielded;
    int has_mdc_weapon;
    int i;
    int wd;
    int armor_bypass;
    int penetrate_ar;
    int ar_bypass_half;
    int sdc_conv;
    int shown;      /* combatfeel-20261210: how hard the hit was, hit_pct() style, for the verb */
    int crit, rolled, rb;   /* crits-20261211 */

    if(!attacker || !defender || raw_damage < 0) return 0;
    sdc_conv = 0;
    shown = 0;
    crit = (__preset_natural && !__pw_active) ? 2 : 1;   /* crits-20261211: a natural 20 is a critical strike */
    rolled = 0;

    {
        string elem;

        elem = lower_case((string)attacker->query_property("last_attack_element") || "");
        /* guidespells1-20261210: Resist Fire (guide): fire, normal and mystic, does half damage */
        if(elem == "fire" && (int)defender->query_property("resist_fire") > time() &&
           !(int)defender->query_property("impervious_fire"))
            raw_damage = raw_damage > 1 ? raw_damage / 2 : 1;
        if(elem == "fire" && (int)defender->query_property("impervious_fire")) {
            message("other_action", (string)defender->query_cap_name() +
                " is untouched by the flames.", environment(defender));
            return 0;
        }
        if((elem == "cold" || elem == "ice") &&
           (int)defender->query_property("impervious_cold")) {
            message("other_action", (string)defender->query_cap_name() +
                " shrugs off the cold.", environment(defender));
            return 0;
        }
        if(elem == "lightning" && (int)defender->query_property("impervious_energy")) {
            message("other_action", (string)defender->query_cap_name() +
                " ignores the electrical discharge.", environment(defender));
            return 0;
        }
    }

    def_race = (string)defender->query_race();
    att_race = (string)attacker->query_race();
    is_mdc_def = is_mdc_being(defender);          /* sdcmdc-20261207: M.D.C. race or mdc_creature */
    is_mdc_atk = (int)RIFTS_D->is_mdc_race(att_race);

    /* Check MDC immunity: SDC attacker cannot harm MDC defender */
    wielded = (object *)attacker->query_wielded();
    has_mdc_weapon = 0;
    if(wielded) {
        for(i = 0; i < sizeof(wielded); i++) {
            if(wielded[i] && (int)RIFTS_D->is_mdc_weapon(wielded[i])) {
                has_mdc_weapon = 1;
                break;
            }
        }
    }
    if(!has_mdc_weapon && (int)attacker->query_property("psi_sword_active") &&
       (!wielded || !sizeof(wielded)))
        has_mdc_weapon = 1;

    /* Check weapon special penetration properties */
    armor_bypass  = 0;
    penetrate_ar  = 0;
    ar_bypass_half = 0;
    if(wielded) {
        for(i = 0; i < sizeof(wielded); i++) {
            if(!wielded[i]) continue;
            if((int)wielded[i]->query_property("armor_bypass"))   armor_bypass  = 1;
            if((int)wielded[i]->query_property("penetrate_ar"))   penetrate_ar  = 1;
            if((int)wielded[i]->query_property("ar_bypass_half")) ar_bypass_half = 1;
        }
    }

    if(__pw_active) {
        /* mdweapons-20261130: a power's own damage. The caster's weapons play no part, and the caller says whether it
           is Mega-Damage (breath) or S.D.C. (telekinetic punch, bio-manipulation, electrokinesis, exorcism). */
        has_mdc_weapon = __pw_md;
        is_mdc_atk     = __pw_md;
        armor_bypass = 0; penetrate_ar = 0; ar_bypass_half = 0;
    }

    /* sdcmdc-20261207: an S.D.C. attack on an M.D.C. target is no longer stopped here (it used to scratch the
       S.D.C. pool, then bounce, before parry and without the weapon's dice). It is parried or dodged like any
       attack, rolls the weapon's own dice (and spends its ammo), and is converted per hit below. */

    /* Autoparry (free, default for Rifts characters). */
    /* Autododge overrides parry if toggled on and attacks remain. */
    /* Autoparry can be disabled via "autoparry off". */
    if(__preset_strike) strike = __preset_strike;   /* combatfeel-20261210: rolled by rifts_melee_attack */
    else {
        strike = random(20) + 1 + query_strike_bonus(attacker);
        if(!__pw_active) strike -= smoke_ranged_penalty(attacker);   /* grenades-20261208: smoke, ranged only */
    }
    if(!__pw_blast && (int)RIFTS_D->is_rifts_race(def_race)) {   /* grenades-20261208: a blast is not parried */
        if((string)defender->getenv("rifts_autododge") == "1") {
            /* crits-20261211 (guide 2178): a natural 20 can only be dodged by another natural 20 */
            if(crit > 1 ? random(20) == 19 : autododge_roll(defender, strike)) {
                message("my_combat",
                    "You dodge " + id_name(attacker, defender) + "'s attack!",
                    defender);
                message("my_combat",
                    id_name(defender, attacker) + " dodges your attack!",
                    attacker);
                tell_observers_combat(environment(attacker), attacker, defender,
                    "$D dodges $A's attack!\n");
                return -1;
            }
        } else if((string)defender->getenv("rifts_autoparry_off") != "1") {
            /* Autoparry  -  costs no APM */
            parry = random(20) + 1;
            /* crits-20261211 (guide 2178): a natural 20 can only be parried by another natural 20 */
            if(crit > 1 ? parry == 20 : parry + query_parry_bonus(defender) >= strike) {
                message("my_combat",
                    "You parry " + id_name(attacker, defender) + "'s attack!",
                    defender);
                message("my_combat",
                    id_name(defender, attacker) + " parries your attack!",
                    attacker);
                tell_observers_combat(environment(attacker), attacker, defender,
                    "$D parries $A's attack!\n");
                return -1;
            }
        }
    }

    /* Add PS damage bonus and Rifts weapon damage to raw_damage. mdweapons-20261130: the weapon's (or the power's) own
       number and the P.S. bonus are kept apart, so on an S.D.C. body only the Mega-Damage part is x MD_TO_SDC and
       the bonus (S.D.C.) is added after it. A power never rolls or spends a wielded weapon. */
    bonus = query_damage_bonus(attacker);
    if(__pw_blast) bonus = 0;                      /* grenades-20261208: a grenade adds no P.S. bonus */
    wd = __pw_active ? 0 : roll_rifts_weapon_damage(attacker);
    base = wd > 0 ? wd : raw_damage;
    if(base < 1) base = 1;
    damage = base + bonus;
    if(damage < 1) damage = 1;
    /* crits-20261211 (guide 2132): the damage bonus is added before doubling */
    damage *= crit;
    if(crit > 1) {
        message("my_combat", "A critical strike!", attacker);
        message("my_combat", capitalize(id_name(attacker, defender)) + " lands a critical strike!", defender);
    }
    /* crits-20261211 (guide 2154, 2182): roll with punch. A hand to hand fighter hit by a blunt, physical blow rolls
       1D20 plus the roll bonus; matching or beating the strike roll halves the damage. Never against a blast or a
       power. */
    if(!__pw_active && !__pw_blast && __preset_strike && (int)RIFTS_D->is_rifts_race(def_race) &&
       (rb = roll_punch_bonus(defender)) >= 0 && blunt_blow(attacker) &&
       random(20) + 1 + rb >= strike) {
        rolled = 1;
        damage = damage > 1 ? damage / 2 : 1;
        message("my_combat", "You roll with the blow.", defender);
        message("my_combat", capitalize(id_name(defender, attacker)) + " rolls with the blow.", attacker);
    }

    actual = 0;

    /* ── MDC defender ────────────────────────────────────────────────────── */

    if(is_mdc_def) {
        /* sdcmdc-20261207 (owner 2026-12-07, N1 Q1-Q3, Q5, Q8; guide 808, 822, 2374): an S.D.C. hit converts on
           its own, 100 S.D.C. = 1 M.D., rounded down, the remainder discarded, nothing carried to the next hit.
           Under 100 it bounces and does nothing. The ordinary P.S. bonus is S.D.C. too: on an M.D. weapon hit it
           converts the same way; M.D.C.-race attackers and M.D. powers keep it as M.D. (mdweapons). built_in_mdc
           keeps its earlier exception (taken 1:1) until the Borg follow-up. */
        if(!has_mdc_weapon && !is_mdc_atk && !(int)defender->query_property("built_in_mdc")) {
            damage = damage / MD_TO_SDC;
            if(damage <= 0) {
                say_sdc_on_mdc(attacker, defender, 0);
                return -1;
            }
            sdc_conv = 1;
        } else if(has_mdc_weapon && !is_mdc_atk) {
            damage = (base + bonus / MD_TO_SDC) * crit;      /* crits-20261211 */
            if(rolled) damage = damage > 1 ? damage / 2 : 1;
        }
        /* Order: tattoo/spell fields and talisman, then body armor
           (skipped by armor_bypass weapons), then body MDC. */
        damage = absorb_protection(defender, damage,
            (has_mdc_weapon || is_mdc_atk || sdc_conv));
        armor = (armor_bypass || damage <= 0) ? 0 :
            find_body_armor(defender, "mdc_armor");
        overflow = damage;
        if(armor) {
            actual   = armor_soak(armor, defender, damage);
            overflow = damage - actual;
        }
        if(overflow > 0) {
            /* allow negative MDC for the death check */
            cur_mdc = (int)defender->query_stats("MDC");
            defender->set_stats("MDC", cur_mdc - overflow);
            actual += overflow;
            if(armor) say_carry_through(defender, overflow, 1);
        }
        if(sdc_conv) say_sdc_on_mdc(attacker, defender, actual);
        else send_mdc_hit_messages(attacker, defender, actual);
        if(actual > 0) damage_trapped_net(defender, actual);
        cur_mdc = (int)defender->query_stats("MDC");
        if(cur_mdc <= -20) { /* approx: -20 MDC = dead */
            message("my_combat", "You are destroyed!", defender);
            tell_observers_subject(environment(defender), defender,
                ({ defender }), "$S is destroyed!\n");
            defender->cease_all_attacks();
            defender->die(attacker);   /* killxp-20261209: the killer goes to die(); cease_all_attacks() above has already cleared the attacker list */
        } else if(cur_mdc <= 0) {
            message("my_combat", "You fall unconscious!", defender);
            tell_observers_subject(environment(defender), defender,
                ({ defender }), "$S collapses, unconscious!\n");
            defender->cease_all_attacks();
        }
        return -1;
    }

    /* ── SDC defender ────────────────────────────────────────────────────── */
    /* Order: MDC-armor bounce check, tattoo/spell fields and talisman, then
       worn body armor (MDC suit first, else SDC suit), then SDC then HP.
       mdweapons-20261130 (owner 2026-11-30): Mega-Damage is absorbed as MD
       by fields, the talisman and MDC armor (1:1); only the MD that reaches
       the body is x MD_TO_SDC, plus the P.S. bonus as S.D.C.; S.D.C. armor
       hit by MD is ruined and the whole hit goes through. S.D.C. attacks are
       unchanged. AR rule unchanged: d20 < AR is a glancing blow. */
    {
        object mdc_arm;
        int md_attack, soaked, through;

        md_attack = (has_mdc_weapon || is_mdc_atk);
        /* fixes-20261201 (owner decision N3, 2026-12-01): a weapon with sdc_vs_sdc (the Ghostly Katana: "MDC to MDC
           beings, SDC to SDC beings") does its dice as S.D.C. to an S.D.C. being, never x MD_TO_SDC. */
        if(!__pw_active && wielded)
            for(i = 0; i < sizeof(wielded); i++)
                if(wielded[i] && (int)wielded[i]->query_property("sdc_vs_sdc")) md_attack = 0;
        mdc_arm   = armor_bypass ? 0 : find_body_armor(defender, "mdc_armor");
        if(mdc_arm && !md_attack) {
            /* sdcmdc-20261207: an S.D.C. hit on M.D.C. armor converts on its own (100 S.D.C. = 1 M.D., rounded
               down, P.S. bonus included); under 100 it bounces. The M.D. then takes the M.D. path: fields and
               talisman, the armor, and any M.D. reaching the body x MD_TO_SDC. */
            if(damage / MD_TO_SDC <= 0) {
                say_sdc_on_mdc(attacker, defender, 0);
                return -1;
            }
            base = damage / MD_TO_SDC;
            bonus = 0;
            md_attack = 1;
            sdc_conv = 1;
        }

        if(md_attack) {
            through = absorb_protection(defender, base, 1);
            if(through <= 0) {
                send_rifts_messages(attacker, defender, 0);
                return -1;
            }
            if(mdc_arm) {
                soaked  = armor_soak(mdc_arm, defender, through);
                through = through - soaked;
                actual  = soaked;
                if(soaked > 0) shown = armor_pct(mdc_arm, soaked);
            } else {
                armor = armor_bypass ? 0 : find_body_armor(defender, "sdc_armor");
                if(armor) {
                    /* MD vs S.D.C. armor: the armor is ruined outright (stays
                       worn) and the whole hit reaches the body. */
                    message("my_combat", "The mega-damage blast tears through your " +
                        (string)armor->query_name() + ".", defender);
                    break_armor(armor, defender);
                }
            }
            if(through > 0) {
                hit_sdc_body(defender, through * MD_TO_SDC + bonus);
                actual += through;
                shown = hit_pct(defender, through * MD_TO_SDC + bonus);
            }
        } else {
            damage = absorb_protection(defender, damage, 0);
            if(damage <= 0) {
                send_rifts_messages(attacker, defender, 0);
                return -1;
            }
            armor = armor_bypass ? 0 : find_body_armor(defender, "sdc_armor");
            if(armor) {
                /* SDC weapon hits SDC armor */
                int ar, ar_roll;
                ar      = (int)armor->query_property("armor_ar");
                ar_roll = ar_bypass_half ? ar / 2 : ar;
                if(!penetrate_ar && ar_roll > 0 && random(20) + 1 < ar_roll) {
                    /* Glancing blow: armor stopped it */
                    message("my_combat",
                        "Your attack glances off " +
                        id_name(defender, attacker) + "'s armor.", attacker);
                    message("my_combat",
                        id_name(attacker, defender) +
                        "'s attack glances off your armor.", defender);
                    return -1;
                }
                soaked  = armor_soak(armor, defender, damage);
                through = damage - soaked;
                actual  = soaked;
                if(soaked > 0) shown = armor_pct(armor, soaked);
                if(through > 0) {
                    hit_sdc_body(defender, through);
                    actual += through;
                    shown = hit_pct(defender, through);
                    say_carry_through(defender, through, 0);
                }
            } else {
                /* No armor: SDC then HP */
                hit_sdc_body(defender, damage);
                actual = damage;
                shown = hit_pct(defender, damage);
            }
        }
    }

    send_rifts_messages(attacker, defender, actual > 0 ? (shown > 0 ? shown : 1) : 0);
    if(actual > 0) damage_trapped_net(defender, actual);

    cur_hp = (int)defender->query_stats("rifts_hp");
    if(cur_hp <= -10) { /* approx: -10 HP = dead */
        message("my_combat", "You die!", defender);
        tell_observers_subject(environment(defender), defender,
            ({ defender }), "$S dies!\n");
        defender->cease_all_attacks();
        defender->die(attacker);   /* killxp-20261209: the killer goes to die(); cease_all_attacks() above has already cleared the attacker list */
    } else if(cur_hp <= 0) {
        message("my_combat", "You fall unconscious!", defender);
        tell_observers_subject(environment(defender), defender,
            ({ defender }), "$S collapses, unconscious!\n");
        defender->cease_all_attacks();
    }
    return -1;
}

/* mdweapons-20261130 (owner 2026-11-30): damage from a psionic power, a spell or a breath weapon through the normal
   parry, protection, armor and body steps, but with the power's own number: no wielded weapon is rolled, no ammo is
   spent, and the caster's weapons never decide whether it is Mega-Damage. is_md 0 = S.D.C. (telekinetic punch,
   bio-manipulation, electrokinesis, exorcism), 1 = Mega-Damage (breath). An error inside is raised again after the
   flags are cleared, so the next melee hit is never treated as a power. */
int apply_power_damage(object attacker, object defender, int dmg, int is_md) {
    int r;
    string err;

    __pw_active = 1;
    __pw_md = is_md ? 1 : 0;
    r = 0;
    err = catch(r = apply_rifts_damage(attacker, defender, dmg));
    __pw_active = 0;
    __pw_md = 0;
    if(err) error(err);
    return r;
}

/* combatfeel-20261210 (owner 2026-12-10, guide rules): one melee attack by a Rifts character. Strike: 1D20 plus the
   strike bonus; 4 or less misses (guide 2116, 2412) and a natural 20 always hits. The defender's parry or dodge,
   protection, armor and body follow in apply_rifts_damage with this strike. Damage: the weapon's own dice there;
   a weapon without dice rolls 1D its weapon class; bare hands 1D4 (guide 2152); plus the P.S. bonus.
   Returns -1 (messages sent) or what apply_rifts_damage returns. */
int rifts_melee_attack(object attacker, object defender) {
    int roll, strike, raw, wc, r;
    object *w;
    string err;

    if(!attacker || !defender) return 0;
    roll = random(20) + 1;
    strike = roll + query_strike_bonus(attacker) - smoke_ranged_penalty(attacker);
    if(roll < 20 && strike <= 4) {
        send_miss_messages(attacker, defender);
        return -1;
    }
    if(strike < 5) strike = 5;
    raw = random(4) + 1;
    w = (object *)attacker->query_wielded();
    if(w && sizeof(w) && w[0] && !(int)w[0]->query_property("damage_num") &&
       (wc = (int)w[0]->query_wc()) > 0)
        raw = random(wc) + 1;
    __preset_strike = strike;
    __preset_natural = (roll == 20);   /* crits-20261211 */
    r = 0;
    err = catch(r = apply_rifts_damage(attacker, defender, raw));
    __preset_strike = 0;
    __preset_natural = 0;
    if(err) error(err);
    return r;
}

/* grenades-20261208 (owner 2026-12-08, N2 Q1-Q9): one grenade blast on one victim, md Mega-Damage. Goes through
   the power path (no wielded weapon rolled, no ammo spent) as Mega-Damage, then protection, armor and body, with
   M.D. reaching an S.D.C. body x MD_TO_SDC. Never parried or dodged, no P.S. bonus. The caller (cmds/mortal/_throw.c)
   picks the victims and the amount. */
int apply_blast_damage(object thrower, object victim, int md) {
    int r;
    string err;

    if(!thrower || !victim || md < 1) return 0;
    __pw_active = 1;
    __pw_md = 1;
    __pw_blast = 1;
    r = 0;
    err = catch(r = apply_rifts_damage(thrower, victim, md));
    __pw_active = 0;
    __pw_md = 0;
    __pw_blast = 0;
    if(err) error(err);
    return r;
}

/* Apply raw MDC damage from a vehicle-mounted weapon.                         */
/* Always treated as MDC weapon: bypasses has_mdc_weapon check.                */
/* MDC defender: drains worn MDC armor first, overflow to MDC pool.            */
/* SDC defender: drains MDC armor if worn, then SDC then rifts_hp.             */
/* weapon_desc: short name of the weapon for message strings ("particle beam").*/
/* Returns -1 (messages already sent). */
int apply_vehicle_mdc_damage(object defender, int raw_damage, string weapon_desc) {
    int cur_mdc;
    int cur_hp;
    int overflow;
    int dmg;
    object armor;
    object env;

    if(!defender || !objectp(defender) || raw_damage < 1) return 0;
    env = environment(defender);
    if(!weapon_desc || !strlen(weapon_desc)) weapon_desc = "vehicle weapon";

    message("my_combat",
        sprintf("The %s hits you hard.", weapon_desc),
        defender);

    /* Same order as apply_rifts_damage: fields/talisman, body armor, body. */
    dmg = absorb_protection(defender, raw_damage, 1);
    armor = (dmg > 0) ? find_body_armor(defender, "mdc_armor") : 0;
    overflow = dmg;
    if(armor) overflow = dmg - armor_soak(armor, defender, dmg);

    if((int)RIFTS_D->is_mdc_race((string)defender->query_race()) ||
       (int)defender->query_property("mdc_creature")) {
        if(overflow > 0) {
            cur_mdc = (int)defender->query_stats("MDC");
            defender->set_stats("MDC", cur_mdc - overflow);
            if(armor) say_carry_through(defender, overflow, 1);
        }
        cur_mdc = (int)defender->query_stats("MDC");
        if(cur_mdc <= -20) {
            message("my_combat", "You are destroyed!", defender);
            tell_observers_subject(env, defender,
                ({ defender }), "$S is destroyed!\n");
            defender->cease_all_attacks();
            defender->die((this_player() && this_player() != defender) ? this_player() : 0);   /* killxp-20261209: the player who fired (this_player()), never the victim; 0 when there is none */
        } else if(cur_mdc <= 0) {
            message("my_combat", "You fall unconscious!", defender);
            tell_observers_subject(env, defender,
                ({ defender }), "$S collapses, unconscious!\n");
            defender->cease_all_attacks();
        }
        return -1;
    }

    /* SDC defender: the MD that gets past fields and MDC armor reaches the body x MD_TO_SDC (mdweapons-20261130,
       owner 2026-11-30: the one constant), S.D.C. then HP. */
    if(overflow > 0) {
        hit_sdc_body(defender, overflow * MD_TO_SDC);
        say_md_to_body(0, defender, overflow, 0);
    }
    cur_hp = (int)defender->query_stats("rifts_hp");
    if(cur_hp <= -10) {
        message("my_combat", "You die!", defender);
        tell_observers_subject(env, defender,
            ({ defender }), "$S dies!\n");
        defender->cease_all_attacks();
        defender->die((this_player() && this_player() != defender) ? this_player() : 0);   /* killxp-20261209: the player who fired (this_player()), never the victim; 0 when there is none */
    } else if(cur_hp <= 0) {
        message("my_combat", "You fall unconscious!", defender);
        tell_observers_subject(env, defender,
            ({ defender }), "$S collapses, unconscious!\n");
        defender->cease_all_attacks();
    }
    return -1;
}

/* Mega-Damage from a spell or psionic power to a Rifts-race being (mdsdc-20261130). Called by the damage spells in
   daemon/rifts_spells_d.c and the damage powers in daemon/rifts_psionics_d.c instead of their own MDC lines.
   - MDC being (an MDC race, or the mdc_creature property): md comes off the MDC pool and the being dies at MDC -20
     or less, the rule those handlers used before.
   - Any other Rifts being: md x MD_TO_SDC through hit_sdc_body (S.D.C. first, then rifts_hp), then the melee rules:
     rifts_hp -10 or less is death, 0 or less is unconsciousness (apply_rifts_damage, the same messages).
   Armor is not consulted (the handlers' rule: magic ignores physical armor). death_msg, when given, is told to the
   target before it dies. Returns 2 when the target died, 1 when it fell unconscious, 0 otherwise. */
int apply_md_to_body(object target, int md, string death_msg) {
    int cur;
    object env;

    if(!target || !objectp(target) || md <= 0) return 0;
    env = environment(target);
    if(is_mdc_being(target)) {                     /* sdcmdc-20261207: the shared test */
        cur = (int)target->query_stats("MDC") - md;
        target->set_stats("MDC", cur);
        if(cur > -20) return 0;
    } else {
        hit_sdc_body(target, md * MD_TO_SDC);
        say_md_to_body(this_player(), target, md, 0);      /* mdweapons-20261130: both numbers */
        cur = (int)target->query_stats("rifts_hp");
        if(cur > 0) return 0;
        if(cur > -10) {
            message("my_combat", "You fall unconscious!", target);
            if(env) tell_observers_subject(env, target,
                ({ target }), "$S collapses, unconscious!\n");
            target->cease_all_attacks();
            return 1;
        }
        message("my_combat", "You die!", target);
        if(env) tell_observers_subject(env, target,
            ({ target }), "$S dies!\n");
        target->cease_all_attacks();
    }
    if(death_msg) tell_object(target, death_msg);
    catch(target->die((this_player() && this_player() != target) ? this_player() : 0));   /* killxp-20261209: the caster (this_player()), never the target; 0 when there is none */
    return 2;
}

/* PPE and ISP regeneration; called from living.c heart_beat() once per hour. */
/* Active rate: 2/hour. Resting/meditating: 6/hour. Ley lines double PPE only. */
void do_rifts_regen(object player) {
    int max_ppe;
    int cur_ppe;
    int max_isp;
    int cur_isp;
    int is_rest;
    int base_regen;
    int ppe_regen;
    int isp_regen;
    object room;

    if(!player || !objectp(player)) return;
    max_ppe = (int)player->query_stats("max_PPE");
    max_isp = (int)player->query_stats("max_ISP");
    if(max_ppe <= 0 && max_isp <= 0) return;

    is_rest = ((string)player->getenv("resting") == "1" ||
               (int)player->query_property("meditating"));
    base_regen = is_rest ? 6 : 2;

    ppe_regen = base_regen;
    room = environment(player);
    if(room && (int)RIFTS_D->room_on_ley_line(room))
        ppe_regen *= 2;

    isp_regen = base_regen;

    if(max_ppe > 0) {
        cur_ppe = (int)player->query_stats("PPE");
        if(cur_ppe < max_ppe) {
            cur_ppe += ppe_regen;
            if(cur_ppe > max_ppe) cur_ppe = max_ppe;
            player->set_stats("PPE", cur_ppe);
        }
    }

    if(max_isp > 0) {
        cur_isp = (int)player->query_stats("ISP");
        if(cur_isp < max_isp) {
            cur_isp += isp_regen;
            if(cur_isp > max_isp) cur_isp = max_isp;
            player->set_stats("ISP", cur_isp);
        }
    }
}

/* ── NPC combat AI (minimal Rifts tactics) ─────────────────────────────────── */

private int query_rifts_health_pct(object who) {
    int cur_mdc;
    int max_mdc;
    int cur_hp;
    int max_hp;
    int cur_sdc;
    int max_sdc;

    if(!who || !objectp(who)) return 100;

    if((int)RIFTS_D->is_mdc_race((string)who->query_race()) ||
       (int)who->query_property("mdc_creature")) {
        cur_mdc = (int)who->query_stats("MDC");
        max_mdc = (int)who->query_stats("max_MDC");
        if(max_mdc > 0) return (cur_mdc * 100) / max_mdc;
    }

    cur_sdc = (int)who->query_stats("SDC");
    max_sdc = (int)who->query_stats("max_SDC");
    if(max_sdc > 0) return (cur_sdc * 100) / max_sdc;

    cur_hp = (int)who->query_stats("rifts_hp");
    max_hp = (int)who->query_stats("max_rifts_hp");
    if(max_hp > 0) return (cur_hp * 100) / max_hp;

    if((int)who->query_max_hp() > 0)
        return ((int)who->query_hp() * 100) / (int)who->query_max_hp();
    return 100;
}

private void npc_try_equip_ranged(object npc) {
    object *inv;
    object ob;
    object *wielded;
    int i;

    if((int)npc->query_property("rifts_no_ranged")) return;
    wielded = (object *)npc->query_wielded();
    if(wielded && sizeof(wielded) && wielded[0] &&
       (int)wielded[0]->query_property("ranged")) return;

    inv = all_inventory(npc);
    if(!inv) return;
    for(i = 0; i < sizeof(inv); i++) {
        ob = inv[i];
        if(!ob || !(int)ob->is_weapon()) continue;
        if(!(int)ob->query_property("ranged")) continue;
        if((int)ob->query_property("ammo_max") > 0 &&
           (int)ob->query_property("current_ammo") <= 0) continue;
        npc->force_me("wield " + (string)ob->query_name() + " in right hand");
        return;
    }
}

private void npc_try_psionic(object npc, object foe) {
    string *psis;
    string psi;
    mapping pdata;
    int isp;
    int cost;
    int damage;
    int last;
    int idx;

    if(!npc || !foe || !(int)npc->query_property("psionic")) return;
    last = (int)npc->query_property("rifts_psi_last");
    if(last > 0 && time() - last < 30) return;
    if(!(int)can_do_attack(npc)) return;

    psis = (string *)npc->query_property("rifts_psionics");
    if(!psis || !pointerp(psis) || !sizeof(psis))
        psis = ({ "mind bolt" });

    idx = random(sizeof(psis));
    psi = (string)RIFTS_PSIONICS_D->normalize_psionic_name(psis[idx]);
    pdata = (mapping)RIFTS_PSIONICS_D->query_psionic(psi);
    if(!mapp(pdata)) return;

    cost = (int)pdata["isp_cost"];
    isp  = (int)npc->query_stats("ISP");
    if(isp < cost) return;

    use_rifts_attack(npc);
    npc->set_stats("ISP", isp - cost);
    npc->set_property("rifts_psi_last", time());

    if((string)pdata["effect"] == "mind_bolt_heavy")
        damage = random(6) + 1 + random(6) + 1 + random(6) + 1 +
                 random(6) + 1 + random(6) + 1 + random(6) + 1;
    else if((string)pdata["effect"] == "pyro_bolt" ||
            (string)pdata["effect"] == "pyro_blast")
        damage = random(6) + 1 + random(6) + 1 + random(6) + 1;
    else
        damage = random(6) + 1 + random(6) + 1 + random(6) + 1;

    tell_observers_combat(environment(npc), npc, foe,
        "$A unleashes " + psi + " at $D!\n");
    apply_rifts_damage(npc, foe, damage);
}

/* ── Alignment shift on NPC death ──────────────────────────────────────────── */
/* Called from std/monster.c::die() when an NPC is killed by a player.         */
/* Shifts the player's alignment slightly based on the slain NPC's moral stance.*/
/* Palladium thresholds (matching score.c):                                     */
/*   Clearly good NPC: alignment > 400 (Scrupulous/Principled)                 */
/*     -> killer loses 5 to 15 alignment (wanton killing of innocents)          */
/*   Clearly evil NPC: alignment <= -300 (Miscreant/Aberrant/Diabolic)         */
/*     -> killer gains 5 to 10 alignment (ridding the world of evil)            */
/*   Neutral/Anarchist/Unprincipled: no shift                                   */
/* The rifts_alignment env var label is synced to match the new numeric value.  */

void npc_died(object npc, object killer) {
    int npc_al;
    int shift;
    int al;
    string new_name;

    if(!npc || !killer) return;
    if(!interactive(killer)) return;

    npc_al = (int)npc->query_alignment();
    shift  = 0;

    if(npc_al > 400) {
        /* Killed a clearly good being */
        shift = -(5 + random(11));
        killer->add_alignment(shift);
        tell_object(killer, "You feel a twinge of remorse.\n");
    } else if(npc_al <= -300) {
        /* Killed a Miscreant, Aberrant, or Diabolic being */
        shift = 5 + random(6);
        killer->add_alignment(shift);
        tell_object(killer, "Ridding the world of that felt right.\n");
    }

    if(!shift) return;

    /* Keep the rifts_alignment env var label in sync with the new value. */
    al = (int)killer->query_alignment();
    if(al > 800)        new_name = "Principled";
    else if(al > 400)   new_name = "Scrupulous";
    else if(al > 0)     new_name = "Unprincipled";
    else if(al > -300)  new_name = "Anarchist";
    else if(al > -700)  new_name = "Miscreant";
    else if(al > -1100) new_name = "Aberrant";
    else                new_name = "Diabolic";
    killer->setenv("rifts_alignment", new_name);
}

void npc_combat_tick(object npc) {
    object foe;
    int flee_pct;
    int health_pct;
    mixed aggr;

    if(!npc || !objectp(npc)) return;
    if(interactive(npc)) return;
    if(!(int)RIFTS_D->is_rifts_race((string)npc->query_race())) return;

    foe = (object)npc->query_current_attacker();
    if(!foe || !objectp(foe)) return;
    if(environment(foe) != environment(npc)) return;

    if((int)npc->query_property("rifts_prefers_ranged"))
        npc_try_equip_ranged(npc);

    if(!(int)npc->query_property("rifts_no_flee")) {
        flee_pct = (int)npc->query_property("rifts_flee_pct");
        if(flee_pct <= 0) {
            aggr = npc->query_aggressive();
            if(intp(aggr) && aggr > 0) flee_pct = 0;
            else flee_pct = 20;
        }
        health_pct = query_rifts_health_pct(npc);
        if(flee_pct > 0 && health_pct < flee_pct && !random(3)) {
            message("other_combat",
                npc->query_cap_name() + " breaks off and retreats!",
                environment(npc), ({ npc, foe }));
            npc->cease_all_attacks();
            npc->run_away();
            return;
        }
    }

    if((int)npc->query_property("psionic") && !random(4))
        npc_try_psionic(npc, foe);
}
