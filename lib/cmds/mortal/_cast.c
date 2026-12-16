/* /cmds/mortal/_cast.c
   Syntax: cast <spell name> [at <target>]
   casting-20261127: every spell also works with no prefix, as one word
   (armorofithan, armorofithan thurtea); see /daemon/magic_words_d.c. */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

#define MAGIC_WORDS_D "/daemon/magic_words_d"

private int do_cast(string spell_name, string target_str, object target);

/* guidespells2-20261210: the target text as typed (case kept), for spells that read it (Seal, Ley Line Transmission). */
private string RawTarget;

int cmd_cast(string str) {
    string spell_name;
    string target_str;
    string joined;
    int i;

    if(!str || !sizeof(str)) {
        write("Cast what spell?  Syntax: cast <spell> [at <target>]\n");
        return 1;
    }

    /* Check player is a Rifts character */
    if(!(int)RIFTS_D->is_rifts_race((string)this_player()->query_race())) {
        notify_fail("You don't have the ability to cast spells.\n");
        return 0;
    }

    if(!(int)RIFTS_D->player_has_magic_access(this_player())) {
        write("You do not know how to cast spells.\n");
        return 1;
    }

    /* Parse "spell name at target" -- split on first " at " */
    i = strsrch(str, " at ");
    if(i > 0) {
        spell_name = lower_case(str[0..i-1]);
        target_str = lower_case(str[i+4..]);
        RawTarget = str[i+4..];
        if(!sizeof(target_str)) target_str = 0;
    } else {
        spell_name = lower_case(str);
        target_str = 0;
        RawTarget = 0;
    }

    spell_name = (string)RIFTS_SPELLS_D->normalize_spell_name(spell_name);
    /* "cast armorofithan", "cast fire-bolt": the one-word and hyphen forms */
    if(!(mapping)RIFTS_SPELLS_D->query_spell(spell_name) &&
       (joined = (string)MAGIC_WORDS_D->spell_for(spell_name)))
        spell_name = joined;
    return do_cast(spell_name, target_str, 0);
}

/* A spell at an object chosen by the caller (the combat opponent). */
int cast_spell_at(string spell_name, object target) {
    if(!this_player() || !spell_name) return 0;
    RawTarget = 0;
    if(!(int)RIFTS_D->is_rifts_race((string)this_player()->query_race())) return 0;
    if(!(int)RIFTS_D->player_has_magic_access(this_player())) return 0;
    return do_cast(spell_name, 0, target);
}

private int do_cast(string spell_name, string target_str, object target) {
    mapping sdata;
    int ppe;
    int ppe_cost;
    int r;

    /* Validate spell exists in the definitions daemon */
    sdata = (mapping)RIFTS_SPELLS_D->query_spell(spell_name);
    if(!sdata) {
        write("You don't know the spell '" + spell_name + "'.\n");
        return 1;
    }

    if(!(int)RIFTS_D->player_knows_spell(this_player(), spell_name)) {
        write("You don't know the spell '" + spell_name + "'.\n");
        return 1;
    }

    /* combatfeel-20261210: Mute (guide: no voice or sound can be uttered) stops the spoken incantation. */
    if((int)this_player()->query_property("muted")) {
        write("You cannot speak the words of a spell while you are mute.\n");
        return 1;
    }

    /* Find target if specified; "me"/"self"/own name target the caster.
       A name that matches no one costs nothing and does nothing. */
    if(!target && target_str) {
        if(target_str == "me" || target_str == "self" ||
           target_str == (string)this_player()->query_name())
            target = this_player();
        else
            target = present(target_str, environment(this_player()));
        /* guidespells2-20261210: something the caster holds (Concealment, Fool's Gold, Seal, Sleep) */
        if(!target) target = present(target_str, this_player());
        if(!target && (string)sdata["range"] == "remote")
            target = find_player(target_str);
        if(!target && !sdata["free_target"]) {
            write("You don't see that here.\n");
            return 1;
        }
    }

    /* Check PPE */
    ppe_cost = (int)sdata["ppe_cost"];
    /* godcast-20261210 (owner 2026-12-10): a godling never runs out of P.P.E.; its spells cost nothing. */
    if(lower_case("" + (string)this_player()->query_race()) == "godling") ppe_cost = 0;
    ppe = (int)this_player()->query_stats("PPE");
    if(ppe < ppe_cost) {
        write("You don't have enough PPE to cast " + spell_name +
              ".  (Need " + ppe_cost + ", have " + ppe + ".)\n");
        return 1;
    }

    /* In combat: one attack, and at most two spells per melee (guide, magic attacks per melee).
       combatfeel-20261210: the attack comes from this turn or the next; nothing is spent when refused. */
    if(sizeof((object *)this_player()->query_attackers()) > 0) {
        r = (int)RIFTS_COMBAT_D->use_spell_action(this_player());
        if(r < 0) {
            write("You are still gathering your magic: another spell in " + (-r) +
                  " second" + (r == -1 ? "" : "s") + ".\n");
            return 1;
        }
        if(!r) {
            write("You have no actions left this melee round.\n");
            return 1;
        }
    }

    /* Deduct PPE */
    this_player()->set_stats("PPE", ppe - ppe_cost);

    /* Apply effect; spells with free text get it as typed (guidespells2-20261210) */
    if(sdata["free_target"]) this_player()->set_property("spell_message", RawTarget);
    RIFTS_SPELLS_D->apply_spell_effect(spell_name, target);
    return 1;
}

/* Called from chat.c after all other command paths have failed.
   Receives the full input string (verb + optional " arg").
   casting-20261127: spells AND psionics, spaced or one-word, through
   /daemon/magic_words_d.c. Returns 0 when nothing the player knows
   matches, so the game answers with its normal "What?". */
int try_spell_shortcut(string str) {
    return (int)MAGIC_WORDS_D->try_words(str);
}

void help() {
    write(
        "Syntax: <spellword> [<target>]\n"
        "        cast <spell name> [at <target>]\n\n"
        "Cast a magic spell.  Costs PPE.  In combat, costs 1 APM.\n\n"
        "The quickest way is to type the spell as one word: drop the spaces,\n"
        "keep every word including \"of\".  Hyphens are optional.\n\n"
        "  Examples:\n"
        "    armorofithan             cast on yourself\n"
        "    armorofithan thurtea     cast on a target\n"
        "    firebolt grunt\n"
        "    globeofdaylight\n"
        "    cast energy bolt at grunt\n\n"
        "Spells that act on the room or on you need no target.  Spells that\n"
        "need one use your current opponent in combat, otherwise they ask\n"
        "\"<Spell> at whom?\".  A name that matches no one gets \"You don't\n"
        "see that here.\" and costs nothing.  If a spell word is one of your\n"
        "commands, add spell (flyspell).  If a spell and a psionic share a name, the spell is\n"
        "used when you know it; \"cast\" always means the spell and \"psi\"\n"
        "always means the power.\n\n"
        "Type <spells> to see your known spells and PPE cost.\n"
    );
}
