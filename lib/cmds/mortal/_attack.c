/* /cmds/mortal/_attack.c
   D-2 (owner 2026-12-01): "attack" is an alias of "kill". Same command, same help.
   No other verb was added. */

#include <std.h>

inherit DAEMON;

int cmd_attack(string str) {
    return (int)"/cmds/mortal/_kill"->cmd_kill(str);
}

int help() {
    return (int)"/cmds/mortal/_kill"->help();
}
