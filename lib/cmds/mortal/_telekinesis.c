// /cmds/mortal/_telekinesis.c
// Shortcut: telekinesis [at <target>]
// casting-20261127: "telekinesis" is both a spell and a psionic. The spell is used
// when the character knows it, otherwise the psionic (owner rule t15u).
// "cast telekinesis" and "psi telekinesis" still force one kind.

#include <std.h>

inherit DAEMON;

int cmd_telekinesis(string str) {
    if((int)"/daemon/magic_words_d"->try_named("telekinesis", str)) return 1;
    return (int)"/cmds/mortal/_psi"->do_psi_power("telekinesis", str);
}
