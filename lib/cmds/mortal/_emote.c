/*    /cmds/mortal/_emote.c
 *    emotes-20261127: the one emote command. There are no per-emote
 *    commands (the soul verbs are on hold, see docs/emote-hold-manifest.md).
 *    The room sees your name, as each viewer knows you, followed by your
 *    text. ':' and ';' are shortcuts for it (std/user/nmsh.c).
 *    Delegated default: no point cost (the old 7 mp cost is gone).
 */

#include <std.h>

inherit DAEMON;

#define SZ 75

int cmd_emote(string str) {
    string insert;
    object env, *inv;
    int i;

    if(this_player()->query_ghost()) {
        notify_fail("A ghost has no feelings.\n");
        return 0;
    }
    while(str && strlen(str) && str[0] == ' ') str = str[1..];
    while(str && strlen(str) && str[<1] == ' ') str = str[0..<2];
    if(!str || str == "") {
        write("Emote what?  Syntax: emote <text>");
        return 1;
    }
    env = environment(this_player());
    if(!env) return 1;
    /* "emote 's sword hums" joins with no space; anything else gets one. */
    if(str[0] == '\'' || str[0] == ',') insert = "";
    else insert = " ";
    write(sprintf("%-="+SZ+"s",
        "You emote: "+(string)this_player()->query_cap_name()+insert+str));
    inv = all_inventory(env);
    for(i = 0; i < sizeof(inv); i++) {
        if(!inv[i] || !living(inv[i]) || inv[i] == this_player()) continue;
        tell_object(inv[i], sprintf("%-="+SZ+"s",
            (string)this_player()->query_display_name(inv[i]) + insert + str));
    }
    return 1;
}

int help() {
    write("Syntax: emote <text>\n"
        "        :<text>\n"
        "        ;<text>\n\n"
        "Shows everyone in the room your name followed by your text.\n"
        "  emote leans on the bar.\n"
        "  Others see: Thurtea leans on the bar.\n\n"
        "See also: pemote, say, whisper\n");
    return 1;
}
/* EOF */
