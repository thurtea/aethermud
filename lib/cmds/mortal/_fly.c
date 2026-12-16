/* casting-20261127: the fly spell or power name works as one word for a
   character who knows it (winged races keep racial flight; they use flyspell). */
// /cmds/mortal/_fly.c
// Racial flight toggle (distinct from the Fly spell).

#include <std.h>
#include <daemons.h>

inherit DAEMON;

static int old_cmd_fly(string str) {
    object pl;

    pl = this_player();
    if(!pl) return 0;
    if(!(int)RIFTS_D->has_race_flag(pl, "flight")) {
        return notify_fail("You cannot fly.\n");
    }
    if(str && (strsrch(lower_case(str), "off") != -1 ||
       strsrch(lower_case(str), "land") != -1)) {
        if(!(int)pl->query_property("racial_flying")) {
            write("You are not flying.\n");
            return 1;
        }
        pl->remove_property("racial_flying");
        write("You fold your wings and land.\n");
        pl->tell_room_living(environment(pl), pl, 0, " lands.\n");
        return 1;
    }
    if((int)pl->query_property("metamorphed") &&
       strsrch(lower_case((string)pl->query_race()), "dragon") != -1) {
        write("You have no wings in this form. Revert with 'metamorph true' first.\n");
        return 1;
    }
    if((int)pl->query_property("racial_flying")) {
        write("You are already airborne. Type 'fly off' to land.\n");
        return 1;
    }
    pl->set_property("racial_flying", 1);
    write("You spread your wings and take to the air.\n");
    pl->tell_room_living(environment(pl), pl, 0, " takes flight.\n");
    return 1;
}

void help() {
    write("Syntax: fly [off|land]\n\n"
        "Racial flight for winged beings. Does not move rooms automatically;\n"
        "use normal exits while airborne. Type 'fly off' to land.\n\n"
        "If you know the Fly spell and have no wings, 'fly' casts it.\n"
        "Winged races cast the spell with 'flyspell' or 'cast fly'.\n");
}

int cmd_fly(string str) {
    /* Winged races keep racial flight on "fly" and "fly off"; they cast the
       Fly spell with flyspell or cast fly.  Anyone else who knows the
       spell casts it with fly. */
    if(str && (strsrch(lower_case(str), "off") != -1 ||
       strsrch(lower_case(str), "land") != -1))
        return old_cmd_fly(str);
    if(this_player() && !(int)RIFTS_D->has_race_flag(this_player(), "flight") &&
       (int)"/daemon/magic_words_d"->try_named("fly", str)) return 1;
    return old_cmd_fly(str);
}
