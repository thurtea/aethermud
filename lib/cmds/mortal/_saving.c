/* /cmds/mortal/_saving.c
   guide1-20261201 (suite guide1 G05, run suite-20261201-174740-991873): "saving throws" (two words): the verb is "saving" answered "What?" because the only
   command was saving_throws (cmds/mortal/_saving_throws.c), although that command's own help named both forms. This
   alias shows the same page. */

#include <std.h>

inherit DAEMON;

int cmd_saving(string str) {
    if(str && lower_case(str) != "throws" && lower_case(str) != "throw") {
        notify_fail("Did you mean: saving throws\n");
        return 0;
    }
    return (int)"/cmds/mortal/_saving_throws"->cmd_saving_throws(0);
}

void help() {
    "/cmds/mortal/_saving_throws"->help();
}
