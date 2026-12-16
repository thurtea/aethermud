// /cmds/mortal/_senseevil.c
// Shortcut: senseevil [at <target>]
// casting-20261127: "sense evil" is both a spell and a psionic. The spell is used
// when the character knows it, otherwise the psionic (owner rule t15u).
// "cast sense evil" and "psi sense evil" still force one kind.

#include <std.h>

inherit DAEMON;

int cmd_senseevil(string str) {
    if((int)"/daemon/magic_words_d"->try_named("sense evil", str)) return 1;
    return (int)"/cmds/mortal/_psi"->do_psi_power("sense evil", str);
}
