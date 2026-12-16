// /d/Praxis/monsters/weapons_vendor.c
// Praxis Monument Square weapons dealer.
// Quest giver: cs_deserter. Trigger: "found him" / "found" to complete.

#include <std.h>
#include <daemons.h>

#define EQ_PATH "/domains/Praxis/equipment/"
#define ECLIP_D "/daemon/eclip_d"
/* eclipshop-20261122: price approved by the owner 2026-11-22. Credits per
   shot restored. A new standard e-clip costs 300 (10 per shot). */
#define RECHARGE_PER_SHOT 2

int do_recharge(string str);

inherit "/std/rifts_vendor";

void create() {
    ::create();

    set_name("Griz");
    set_npc_name("Griz");
    set_id( ({ "griz", "weapons vendor", "vendor", "dealer", "merchant", "arms dealer" }) );
    set_short("Griz, weapons dealer");
    set_long(
        "A barrel-chested man with a mechanical right arm and a permanent "
        "squint from years of downrange work. His workbench is covered in\n"
        "disassembled energy weapons and tools. A hand-painted sign above\n"
        "him reads: GRIZ ARMS: NO CREDIT, NO PITY.\n"
        "\nHe sells weapons, recharges e-clips and repairs armor. Try 'list',\n"
        "'buy <item>', 'recharge <clip>' or 'recharge all'.\n"
        "Say 'repair' to ask about armor repair prices.");
    set_level(5);
    set_max_hp(100);
    set_hp(100);
    set_aggressive(0);
    set_moving(0);
    set_gender("male");
    set_race("human");
    set_alignment(0);
    set_body_type("human");

    add_response("hello", "Griz nods once. 'Browse the list. Credits only.'");
    add_response("hi", "Griz nods once. 'Browse the list. Credits only.'");
    add_response("list", "Griz says: Type 'list' to see my stock.");
    add_response("buy", "Griz says: Type 'buy <item>' to purchase. Credits only.");
    add_response("sell", "Griz says: I don't buy. Try the black market.");
    add_response("repair", "Griz says: 'repair <armor name>'. MDC costs 100 credits per point. SDC runs 10 per point. Minimum charge applies.");
    add_response("fix", "Griz says: 'repair <armor name>'. MDC costs 100 credits per point. SDC runs 10 per point.");
    add_response("recharge", "Griz says: 'recharge <clip>' or 'recharge all'. " + RECHARGE_PER_SHOT + " credits per shot restored. Clips you carry, not weapons.");
    add_response("prices", "Griz says: Type 'list' for current prices.");
    add_response("work", "");
    add_response("bounty", "");
    add_response("quest", "");
    add_response("found", "");
    add_response("bye", "Griz grunts. 'Watch your six out there.'");
    add_response("help", "Griz says: 'list' shows my stock. 'buy <name>' buys it. 'recharge <clip>' tops up an e-clip.");
    set_default_response("Griz shrugs and goes back to cleaning his rifle.");

    set_shop_sells(0);
    set_shop_items(([
        "cp-40" : ({ EQ_PATH+"cp40_laser.c", 12000, "CP-40 pulse laser rifle" }),
        "cp40" : ({ EQ_PATH+"cp40_laser.c", 12000, "CP-40 pulse laser rifle" }),
        "cp-30" : ({ EQ_PATH+"cp30_laser.c", 6000, "CP-30 heavy laser pistol" }),
        "cp30" : ({ EQ_PATH+"cp30_laser.c", 6000, "CP-30 heavy laser pistol" }),
        "c-18" : ({ EQ_PATH+"c18_pistol.c", 4500, "C-18 laser pistol" }),
        "c18" : ({ EQ_PATH+"c18_pistol.c", 4500, "C-18 laser pistol" }),
        "vibro-knife": ({ EQ_PATH+"vibro_knife.c", 2000, "vibro-knife" }),
        "vibro knife": ({ EQ_PATH+"vibro_knife.c", 2000, "vibro-knife" }),
        "vibro-sword": ({ EQ_PATH+"vibro_sword.c", 5000, "vibro-sword" }),
        "vibro sword": ({ EQ_PATH+"vibro_sword.c", 5000, "vibro-sword" }),
        "e-clip" : ({ EQ_PATH+"e_clip.c", 300, "standard e-clip (30 shots)" }),
        "eclip" : ({ EQ_PATH+"e_clip.c", 300, "standard e-clip (30 shots)" }),
        "clip" : ({ EQ_PATH+"e_clip.c", 300, "standard e-clip (30 shots)" }),
        "long e-clip" : ({ EQ_PATH+"ammo/e_clip_long.c", 500, "long e-clip (60 shots)" }),
        "long clip"   : ({ EQ_PATH+"ammo/e_clip_long.c", 500, "long e-clip (60 shots)" }),
        "frag grenade"  : ({ EQ_PATH+"grenades/frag_grenade.c",   250, "fragmentation grenade" }),
        "frag"          : ({ EQ_PATH+"grenades/frag_grenade.c",   250, "fragmentation grenade" }),
        "he grenade"    : ({ EQ_PATH+"grenades/he_grenade.c",     200, "high explosive grenade" }),
        "high explosive grenade": ({ EQ_PATH+"grenades/he_grenade.c", 200, "high explosive grenade" }),
        "plasma grenade": ({ EQ_PATH+"grenades/plasma_grenade.c", 350, "plasma grenade" }),
        "plasma"        : ({ EQ_PATH+"grenades/plasma_grenade.c", 350, "plasma grenade" }),
        "smoke grenade" : ({ EQ_PATH+"grenades/smoke_grenade.c",   70, "smoke grenade" }),
        "smoke"         : ({ EQ_PATH+"grenades/smoke_grenade.c",   70, "smoke grenade" })
    ]));
}

void init() {
    ::init();
    add_action("do_repair", "repair");
    add_action("do_recharge", "recharge");
}

/* Clips carried directly (not inside a container), the ones needing charge first. */
private object *carried_clips(string what) {
    object *inv, *need, *full;
    int i;

    need = ({});
    full = ({});
    inv = all_inventory(this_player());
    for(i = 0; i < sizeof(inv); i++) {
        if(!(int)ECLIP_D->is_clip(inv[i])) continue;
        if(what && !(int)inv[i]->id(what) &&
           strsrch(lower_case((string)inv[i]->query_short() + ""), what) == -1) continue;
        if((int)ECLIP_D->query_charge(inv[i]) < (int)ECLIP_D->query_capacity(inv[i]))
            need += ({ inv[i] });
        else
            full += ({ inv[i] });
    }
    return need + full;
}

/* recharge <clip> | recharge all. Pays for exactly the shots restored;
   all or nothing: with too few credits nothing is charged or changed. */
int do_recharge(string str) {
    object tp, env, ob;
    object *clips;
    int i, shots, cost, n, before;

    tp = this_player();
    if(!tp) return 0;
    if(!str || !sizeof(str)) {
        say_here("Recharge what? 'recharge <clip>' or 'recharge all'. " +
            RECHARGE_PER_SHOT + " credits per shot.");
        return 1;
    }
    str = lower_case(str);
    if(str == "all") clips = carried_clips(0);
    else {
        clips = carried_clips(str);
        if(!sizeof(clips)) {
            ob = present(str, tp);
            if(ob && (int)ob->query_property("ranged"))
                say_here("I charge clips, not guns. Unload it into a clip, or reload it from a charged one.");
            else if(ob)
                say_here("That's not an e-clip.");
            else
                say_here("I don't see an e-clip like that on you. Clips in packs stay in packs: take them out.");
            return 1;
        }
        clips = clips[0..0];
    }
    shots = 0;
    for(i = 0; i < sizeof(clips); i++)
        shots += (int)ECLIP_D->query_capacity(clips[i]) - (int)ECLIP_D->query_charge(clips[i]);
    if(!sizeof(clips) || shots <= 0) {
        say_here(sizeof(clips) ? "Already full. Nothing to charge." : "You aren't carrying any e-clips.");
        return 1;
    }
    cost = shots * RECHARGE_PER_SHOT;
    if((int)tp->query_money("credits") < cost) {
        say_here(shots + " shot" + (shots == 1 ? "" : "s") + " to restore, " + cost +
            " credits. You have " + (int)tp->query_money("credits") + ". No credit, no pity.");
        return 1;
    }
    tp->add_money("credits", -cost);
    n = 0;
    for(i = 0; i < sizeof(clips); i++) {
        before = (int)ECLIP_D->query_charge(clips[i]);
        if(before >= (int)ECLIP_D->query_capacity(clips[i])) continue;
        ECLIP_D->set_charge(clips[i], (int)ECLIP_D->query_capacity(clips[i]));
        n += (int)ECLIP_D->query_charge(clips[i]) - before;
    }
    if(n != shots) tp->add_money("credits", (shots - n) * RECHARGE_PER_SHOT);
    write("Griz plugs " + (sizeof(clips) == 1 ? (string)clips[0]->query_short() :
        sizeof(clips) + " e-clips") + " into his bench charger. " + n + " shot" +
        (n == 1 ? "" : "s") + " restored for " + (n * RECHARGE_PER_SHOT) + " credits.\n");
    env = environment(this_object());
    if(env) tell_room(env, "Griz recharges " + (string)tp->query_cap_name() +
        "'s e-clips.\n", ({ this_object(), tp }));
    return 1;
}

int do_repair(string str) {
    object tp, armor, env;
    object *inv;
    int max_mdc, cur_mdc, missing, cost, i, broken;
    string unit;

    tp = this_player();
    if(!tp) return 0;
    if(!str || !sizeof(str)) {
        say_here("Repair what? Name a piece of armor you're wearing or carrying.");
        return 1;
    }
    armor = 0;
    inv = all_inventory(tp);
    for(i = 0; i < sizeof(inv); i++) {
        if(inv[i] && (int)inv[i]->is_armour() && (int)inv[i]->id(str)) {
            armor = inv[i];
            break;
        }
    }
    if(!armor) {
        if(present(str, tp))
            say_here("That's not armor. I only fix armor.");
        else
            say_here("I don't see that on you.");
        return 1;
    }
    /* Real state from the combat daemon: 0 + armor_broken = ruined.
       Only armor with an MDC/SDC capacity field can be repaired. */
    unit = (string)RIFTS_COMBAT_D->armor_unit(armor);
    if(unit != "mdc" && unit != "sdc") {
        say_here("I can't repair that. It's not MDC or SDC rated armor.");
        return 1;
    }
    max_mdc = (int)RIFTS_COMBAT_D->armor_max(armor);
    cur_mdc = (int)RIFTS_COMBAT_D->armor_current(armor);
    broken  = (int)RIFTS_COMBAT_D->armor_is_broken(armor);
    missing = max_mdc - cur_mdc;
    if(missing <= 0 && !broken) {
        say_here("That armor is already at full " + upper_case(unit) +
            ". No work needed.");
        return 1;
    }
    /* 100 credits per MDC point (min 200), 10 per SDC point (min 50). */
    if(unit == "mdc") { cost = missing * 100; if(cost < 200) cost = 200; }
    else              { cost = missing * 10;  if(cost < 50)  cost = 50;  }
    if((int)tp->query_money("credits") < cost) {
        say_here("Repairing that will cost " + cost +
            " credits. You're short.");
        return 1;
    }
    tp->add_money("credits", -cost);
    if(!(int)RIFTS_COMBAT_D->repair_armor(armor)) {
        tp->add_money("credits", cost);
        say_here("Something's wrong with this piece. I can't work on it.");
        return 1;
    }
    write("Griz works on your " + (string)armor->query_name() +
        " and bills you " + cost + " credits. Back to " + max_mdc + " " +
        upper_case(unit) + "." +
        (broken ? " It is no longer ruined." : "") + "\n");
    env = environment(this_object());
    if(env) tell_room(env, "Griz repairs " +
        (string)tp->query_cap_name() + "'s " +
        (string)armor->query_name() + ".\n",
        ({ this_object(), tp }));
    if((int)FACTION_D->is_cs_ally(tp))
        say_here("CS gear takes a beating and comes back. Good armor.");
    else if((int)FACTION_D->query_rep(tp, "coalition") <= -100)
        say_here("Done. Don't tell anyone I touched it.");
    return 1;
}

void catch_tell(string str) {
    string a, b;
    object tp;

    if(sscanf(str, "%s says: %s", a, b) != 2) return;
    b = lower_case(b);

    if(strsrch(b, "work") != -1 || strsrch(b, "bounty") != -1 ||
       strsrch(b, "quest") != -1) {
        tp = this_player();
        if(tp) call_out("offer_cs_deserter", 1, tp);
        return;
    }

    if(strsrch(b, "found") != -1) {
        tp = this_player();
        if(tp) call_out("try_complete_deserter", 1, tp);
        return;
    }

    /* Faction-aware greeting: overrides static add_response */
    if(strsrch(b, "hello") != -1 || strsrch(b, "hi") != -1) {
        tp = this_player();
        if(!tp) { ::catch_tell(str); return; }
        if((int)FACTION_D->is_cs_ally(tp))
            say_here("Griz glances up. 'CS contract? Check the list. Got fresh stock.'");
        else if((int)FACTION_D->query_rep(tp, "coalition") <= -100)
            say_here("Griz watches you. 'Credits upfront. No exceptions, no trouble.'");
        else
            say_here("Griz nods once. 'Browse the list. Credits only.'");
        return;
    }

    ::catch_tell(str);
}

void offer_cs_deserter(object tp) {
    if(!tp || !objectp(tp)) return;
    if((int)QUEST_D->is_quest_complete(tp, "cs_deserter") ||
       (int)QUEST_D->is_quest_active(tp, "cs_deserter")) {
        say_here("I'm still waiting on you. Find that deserter.");
        return;
    }
    say_here("There's a CS soldier who went AWOL. Hiding around here somewhere. "
             "My contact at the checkpoint will pay for a location. Find him, "
             "come back and say 'found him'. Pay is good.");
    catch(QUEST_D->start_quest(tp, "cs_deserter"));
}

void try_complete_deserter(object tp) {
    mapping aq, prog;

    if(!tp || !objectp(tp)) return;
    if(!(int)QUEST_D->is_quest_active(tp, "cs_deserter")) {
        say_here("Found what? I don't know what you're talking about.");
        return;
    }
    aq = (mapping)QUEST_D->query_active_quests(tp);
    prog = (mapping)aq["cs_deserter"];
    if(!mapp(prog) || (int)prog["deserter_found"] < 1) {
        say_here("You haven't found him yet. Check the alleys off Market Street.");
        return;
    }
    say_here("Location confirmed. My contact handles the rest. Here's your pay. "
             "Don't ask what happens next.");
    catch(QUEST_D->complete_quest(tp, "cs_deserter"));
}
