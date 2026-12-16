/* /cmds/mortal/_psi.c
   Syntax: psi <psionic> [at <target>]
   casting-20261127: every power also works with no prefix, as one word
   (bioregeneration, mindbolt grunt); see /daemon/magic_words_d.c.
   psiknight-20261129: "psi psi-sword" by a Cyber-Knight runs the
   Cyber-Knight psi-sword toggle (/cmds/mortal/_psisword.c). */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

#define MAGIC_WORDS_D "/daemon/magic_words_d"

private int do_psi(string psi_name, string target_str, object target);

int cmd_psi(string str) {
    string psi_name;
    string target_str;
    string joined;
    int i;

    if(!str || !sizeof(str)) {
        write("Use which psionic power?  Syntax: psi <power> [at <target>]\n");
        return 1;
    }

    /* psiknight-20261129: before the psionic checks, which a Cyber-Knight's
       OCC power does not go through (the toggle checks the OCC and ISP). */
    if((int)MAGIC_WORDS_D->ck_psi_sword(this_player(), lower_case(str), 0)) return 1;

    if(!(int)RIFTS_D->is_rifts_race((string)this_player()->query_race())) {
        notify_fail("You do not have psionic abilities.\n");
        return 0;
    }

    if(!(int)RIFTS_D->player_has_psi_access(this_player())) {
        write("You do not have psionic abilities.\n");
        return 1;
    }

    /* Parse "psionic at target" */
    i = strsrch(str, " at ");
    if(i > 0) {
        psi_name   = lower_case(str[0..i-1]);
        target_str = lower_case(str[i+4..]);
        if(!sizeof(target_str)) target_str = 0;
    } else {
        psi_name   = lower_case(str);
        target_str = 0;
    }

    psi_name = (string)RIFTS_PSIONICS_D->normalize_psionic_name(psi_name);
    /* "psi bioregeneration", "psi psisword": the one-word and hyphen forms */
    if(!(mapping)RIFTS_PSIONICS_D->query_psionic(psi_name) &&
       (joined = (string)MAGIC_WORDS_D->psionic_for(psi_name)))
        psi_name = joined;
    return do_psi(psi_name, target_str, 0);
}

/* A power at an object chosen by the caller (the combat opponent). */
int use_psionic_at(string psi_name, object target) {
    if(!this_player() || !psi_name) return 0;
    if(!(int)RIFTS_D->is_rifts_race((string)this_player()->query_race())) return 0;
    if(!(int)RIFTS_D->player_has_psi_access(this_player())) return 0;
    return do_psi(psi_name, 0, target);
}

private int do_psi(string psi_name, string target_str, object target) {
    mapping pdata;
    int isp;
    int isp_cost;

    pdata = (mapping)RIFTS_PSIONICS_D->query_psionic(psi_name);
    if(!pdata) {
        write("You don't know the psionic power '" + psi_name + "'.\n");
        return 1;
    }

    if(!(int)RIFTS_D->player_knows_psionic(this_player(), psi_name)) {
        write("You don't know the psionic power '" + psi_name + "'.\n");
        return 1;
    }

    isp_cost = (int)pdata["isp_cost"];
    /* godcast-20261210 (owner 2026-12-10, godlings never run out): a godling's powers cost no I.S.P. */
    if(lower_case("" + (string)this_player()->query_race()) == "godling") isp_cost = 0;
    isp = (int)this_player()->query_stats("ISP");
    if(isp < isp_cost) {
        write("You don't have enough ISP.  (Need " + isp_cost +
              ", have " + isp + ".)\n");
        return 1;
    }

    if(!target && target_str) {
        if((string)pdata["range"] == "remote")
            target = RIFTS_PSIONICS_D->find_psi_remote_target(this_player(), target_str);
        if(!target)
            target = present(target_str, environment(this_player()));
        if(!target) {
            write("You don't see that here.\n");
            return 1;
        }
    }

    if(target && userp(target) && target != this_player() &&
       !creatorp(this_player()) &&
       !(int)this_player()->knows_player((string)target->query_name())) {
        write("You don't know anyone by that name well enough to focus "
              "your psionics on them. Try 'introduce' when you meet them "
              "in person.\n");
        return 1;
    }

    /* In combat: spend an APM */
    if(sizeof((object *)this_player()->query_attackers()) > 0) {
        /* casting-20261127: one attack from this round, or a message and no cost. */
        if(!(int)RIFTS_COMBAT_D->use_power_action(this_player())) {
            write("You have no actions left this melee round.\n");
            return 1;
        }
    }

    /* Deduct ISP */
    this_player()->set_stats("ISP", isp - isp_cost);

    /* Apply effect */
    RIFTS_PSIONICS_D->apply_psionic_effect(psi_name, target);
    return 1;
}

int do_psi_power(string psi_name, string args) {
    string cmd;

    if(!psi_name || !sizeof(psi_name)) return 0;
    if(!args || !sizeof(args))
        cmd = psi_name;
    else
        cmd = psi_name + " at " + args;
    return cmd_psi(cmd);
}

int do_telepathy_send(string target_str, string message) {
    object target;
    mapping pdata;
    int isp;
    int isp_cost;
    string psi_name;

    psi_name = "telepathy";
    if(!target_str || !sizeof(target_str)) {
        write("Telepathy whom?  Syntax: telepathy <target> <message>\n");
        return 1;
    }
    if(!message || !sizeof(message)) {
        write("What message do you want to send?\n");
        return 1;
    }

    if(!(int)RIFTS_D->is_rifts_race((string)this_player()->query_race())) {
        write("You do not have psionic abilities.\n");
        return 1;
    }

    if(!(int)RIFTS_D->player_has_psi_access(this_player())) {
        write("You do not have psionic abilities.\n");
        return 1;
    }

    pdata = (mapping)RIFTS_PSIONICS_D->query_psionic(psi_name);
    if(!pdata) {
        write("You don't know the psionic power '" + psi_name + "'.\n");
        return 1;
    }

    if(!(int)RIFTS_D->player_knows_psionic(this_player(), psi_name)) {
        write("You don't know the psionic power '" + psi_name + "'.\n");
        return 1;
    }

    isp_cost = (int)pdata["isp_cost"];
    /* godcast-20261210 (owner 2026-12-10, godlings never run out): a godling's powers cost no I.S.P. */
    if(lower_case("" + (string)this_player()->query_race()) == "godling") isp_cost = 0;
    isp = (int)this_player()->query_stats("ISP");
    if(isp < isp_cost) {
        write("You don't have enough ISP.  (Need " + isp_cost +
              ", have " + isp + ".)\n");
        return 1;
    }

    target = present(target_str, environment(this_player()));
    if(!target || !living(target))
        target = find_living(target_str);
    /* comms-20261122: a player is reached only when sender and target have
       been introduced to each other (both know the other); a typed login
       name alone is not enough. Not found, unknown, one-sided and invisible
       targets get the SAME answer, so it reveals nothing. Staff senders keep
       their access. */
    if(!target || !living(target) ||
       (userp(target) && !creatorp(this_player()) &&
        (!(int)this_player()->knows_player((string)target->query_name()) ||
         !(int)target->knows_player((string)this_player()->query_name()) ||
         (int)target->query_invis(this_player())))) {
        write("You cannot reach the mind of anyone like that. Telepathy reaches "
              "a character you have been introduced to.\n");
        return 1;
    }
    if(userp(target) && !interactive(target)) {
        write((string)target->query_display_name(this_player()) +
              " is link-dead and cannot hear you.\n");
        return 1;
    }
    if((int)target->query_property("mind_blocked")) {
        write((string)target->query_display_name(this_player()) +
              "'s mind is shielded. Your message cannot get through.\n");
        return 1;
    }

    if(sizeof((object *)this_player()->query_attackers()) > 0) {
        /* casting-20261127: one attack from this round, or a message and no cost. */
        if(!(int)RIFTS_COMBAT_D->use_power_action(this_player())) {
            write("You have no actions left this melee round.\n");
            return 1;
        }
    }

    this_player()->set_stats("ISP", isp - isp_cost);
    RIFTS_PSIONICS_D->apply_telepathy_send(target, message);
    return 1;
}

int do_telepathy(string str) {
    string target_str;
    string message;
    int i;

    if(!str || !sizeof(str)) {
        write("Telepathy whom?  Syntax: telepathy <target> [message]\n");
        return 1;
    }
    i = strsrch(str, " ");
    if(i < 0)
        return do_psi_power("telepathy", str);

    target_str = lower_case(str[0..i - 1]);
    message = str[i + 1..];
    if(!message || !sizeof(message))
        return do_psi_power("telepathy", target_str);

    return do_telepathy_send(target_str, message);
}

void help() {
    write(
        "Syntax: <powerword> [<target>]\n"
        "        psi <power> [at <target>]\n\n"
        "Activate a psionic ability.  Costs ISP.  In combat, costs 1 APM.\n\n"
        "The quickest way is to type the power as one word: drop the spaces\n"
        "and keep every word.  Hyphens are optional.\n\n"
        "  Examples:\n"
        "    telepathy thurtea hello   send a thought to someone you know\n"
        "    bioregeneration            same as bio-regeneration\n"
        "    mindbolt grunt\n"
        "    psi telekinesis at crate\n\n"
        "Powers that act on the room or on you need no target.  Powers that\n"
        "need one use your current opponent in combat, otherwise they ask\n"
        "\"<Power> at whom?\".  A name that matches no one gets \"You don't\n"
        "see that here.\" and costs nothing.  If a power word is one of your\n"
        "commands, add psi (psiswordpsi).  If a spell and a psionic share a name, the\n"
        "spell is used when you know it; \"psi\" always means the power.\n"
        "Reaching another player's mind needs an introduction first.\n\n"
        "Type <psionics> to see your known powers and ISP cost.\n"
    );
}
