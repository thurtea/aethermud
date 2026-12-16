// /cmds/mortal/_magicnet.c
// Shortcut for magic net: magicnet [target]
// casting-20261127: the same rules as every other spell word, through
// /daemon/magic_words_d.c: in combat with no target it goes at the current
// opponent and uses one action of the melee round ("You have no actions
// left this melee round." at no cost when none are left); out of combat
// with no target "Magic net at whom?  Syntax: magicnet <target>"; a name
// that matches no one "You don't see that here." at no cost.

#include <std.h>
#include <daemons.h>

inherit DAEMON;

int cmd_magicnet(string str) {
    if(!(int)RIFTS_D->is_rifts_race((string)this_player()->query_race()))
        return notify_fail("You don't have the ability to cast spells.\n");
    if(!(int)RIFTS_D->player_knows_spell(this_player(), "magic net"))
        return notify_fail("You do not know the magic net spell.\n");
    if((int)"/daemon/magic_words_d"->try_named("magicnet", str)) return 1;
    write("You do not know how to cast spells.\n");
    return 1;
}

void help() {
    write("Syntax: magicnet [target]\n\n"
        "Cast magic net at a target. In combat with no target it goes at\n"
        "your current opponent and uses one of your actions that melee round.\n"
        "Also: magic-net, magicnetspell, cast magic net at <target>\n");
}
