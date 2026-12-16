/* casting-20261127: the psisword spell or power name works as one word for a
   character who knows it (Cyber-Knights keep their toggle). */
/* /cmds/mortal/_psisword.c
 * Syntax: psisword  (toggle on/off)
 * Cyber-Knight only. Manifests a blade of psychic energy. Costs 10 ISP.
 * psitimer-20261129 (staged on the casting-20261127 version): the fade time is
 * kept on the player as psi_sword_until and checked by the player's heart_beat
 * (/std/user.c), which calls expire_psi_sword(). No call_out on this object, so
 * unloading it cannot lose the timer (same pattern as metamorph_until in
 * /cmds/mortal/_metamorph.c).
 */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

static int old_cmd_psisword(string str) {
    string occ;
    int isp;
    int level;
    int dur;

    occ = lower_case((string)this_player()->getenv("rifts_occ"));
    if(!occ) occ = "";
    if(strsrch(occ, "cyber-knight") == -1 &&
       strsrch(occ, "cyber knight") == -1) {
        write("Only Cyber-Knights can manifest a psi-sword.\n");
        return 1;
    }

    if((int)this_player()->query_property("psi_sword_active")) {
        this_player()->set_property("psi_sword_active", 0);
        this_player()->set_property("psi_sword_until", 0);
        write("The psi-sword fades.\n");
        say(this_player()->query_cap_name() +
            "'s shimmering energy blade dissipates.");
        return 1;
    }

    isp = (int)this_player()->query_stats("ISP");
    if(isp < 10) {
        write("Not enough ISP to manifest the psi-sword. "
              "(Need 10, have " + isp + ".)\n");
        return 1;
    }

    this_player()->set_stats("ISP", isp - 10);
    this_player()->set_property("psi_sword_active", 1);
    this_player()->set_property("psi_sword_damage", "2d6");

    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    dur = level * 300;
    this_player()->set_property("psi_sword_until", time() + dur);

    write("A blade of psychic energy crackles to life in your hand, "
          "visible only as a shimmer in the air.\n"
          "Damage: 2d6 MDC. Duration: " + (dur / 60) + " minutes.\n");
    say(this_player()->query_cap_name() +
        " extends a hand as a faint energy blade materializes from their will.");
    return 1;
}

/* Called from /std/user.c heart_beat when psi_sword_until has passed. */
void expire_psi_sword(object who) {
    if(!objectp(who)) return;
    who->set_property("psi_sword_until", 0);
    if(!(int)who->query_property("psi_sword_active")) return;
    who->set_property("psi_sword_active", 0);
    tell_object(who, "The psi-sword fades.\n");
}

void help() {
    write(
        "Syntax: psisword\n\n"
        "Cyber-Knight only. Toggle a blade of psychic energy in your dominant hand.\n"
        "  Cost: 10 ISP\n"
        "  Damage: 2d6 MDC (penetrates MDC targets)\n"
        "  Duration: 5 minutes per level\n"
        "  Use 'psisword' again to deactivate early.\n\n"
        "The psi-sword works only while unarmed (no weapon wielded).\n"
    );
}

int cmd_psisword(string str) {
    string occ;

    /* Cyber-Knights keep their own psi-sword toggle; everyone else who
       knows the Psi-Sword power gets the power.  psiswordpsi always means
       the power. */
    occ = lower_case((string)this_player()->getenv("rifts_occ"));
    if(!occ) occ = "";
    if(strsrch(occ, "cyber-knight") == -1 && strsrch(occ, "cyber knight") == -1 &&
       (int)"/daemon/magic_words_d"->try_named("psisword", str)) return 1;
    return old_cmd_psisword(str);
}
