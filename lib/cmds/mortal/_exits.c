/* /cmds/mortal/_exits.c
   D-2 (owner 2026-12-01): "exits" prints the same exit line a look already shows
   (std/user.c describe_current_room). Darkness uses the same light test as that look. */

#include <std.h>

inherit DAEMON;

int cmd_exits(string str) {
    object env;
    string *exits_list, exit_word, exit_str;
    int light, exit_count;

    if(str && strlen(str)) {
        notify_fail("Syntax: exits\n");
        return 0;
    }
    env = environment(this_player());
    if(!env) {
        notify_fail("You are nowhere.\n");
        return 0;
    }
    light = effective_light(this_player());
    if(light > 6 || light < 1) {
        if(light > 6) write("It is too bright to see.\n");
        else if(light > -2) write("It is dark.\n");
        else if(light > -4) write("It is quite dark.\n");
        else if(light > -6) write("It is very dark.\n");
        else write("It is completely dark.\n");
        return 1;
    }
    exits_list = (string *)env->query_exits();
    if(!exits_list || !sizeof(exits_list))
        write("There are no exits.\n");
    else if(sizeof(exits_list) == 1)
        write("There is one exit: " + exits_list[0] + "\n");
    else {
        exit_count = sizeof(exits_list);
        switch(exit_count) {
        case  2: exit_word = "two";    break;
        case  3: exit_word = "three";  break;
        case  4: exit_word = "four";   break;
        case  5: exit_word = "five";   break;
        case  6: exit_word = "six";    break;
        case  7: exit_word = "seven";  break;
        case  8: exit_word = "eight";  break;
        case  9: exit_word = "nine";   break;
        case 10: exit_word = "ten";    break;
        default: exit_word = sprintf("%d", exit_count); break;
        }
        exit_str = "There are " + exit_word + " exits: " + implode(exits_list, ", ");
        write(exit_str + "\n");
    }
    return 1;
}

int help() {
    write("Command: exits\nSyntax: exits\n"
          "Lists the ways out of the room you are in, the same line look shows.\n"
          "See also: look\n");
    return 1;
}
