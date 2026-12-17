/* /cmds/mortal/_touch.c
   Activate a tattoo by body location or by tattoo name.
   Syntax: touch <location or tattoo name> tattoo [target]
   Examples:
     touch right forearm tattoo
     touch flaming sword tattoo
     touch right hand tattoo goblin
   saytouch-20261129 (owner request 2026-11-29): the words before "tattoo"
   may name the tattoo as well as the location ("touch flaming sword
   tattoo"); the same lookup as the bare form "touch flaming sword". */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

string resolve_location(object player, string what);

/* The body location of the player's tattoo that 'what' names: an exact
   location, an exact tattoo name, or a tattoo name that starts with the
   words given (spaces or underscores). "" when nothing matches. */
string resolve_location(object player, string what) {
    mapping tattoos;
    string *locs;
    string arg_under, tname;
    int j;

    tattoos = (mapping)TATTOO_D->query_tattoo_powers(player);
    if(!mapp(tattoos) || !sizeof(keys(tattoos))) return "";
    locs = keys(tattoos);
    what = lower_case(what);

    /* Exact location match */
    if(tattoos[what]) return what;

    /* Name match */
    for(j = 0; j < sizeof(locs); j++)
        if(lower_case((string)tattoos[locs[j]]) == what) return locs[j];

    /* Partial / underscore name match */
    arg_under = replace_string(what, " ", "_");
    for(j = 0; j < sizeof(locs); j++) {
        tname = replace_string(lower_case((string)tattoos[locs[j]]), " ", "_");
        if(strsrch(tname, arg_under) == 0 || strsrch(arg_under, tname) == 0)
            return locs[j];
    }
    return "";
}

int cmd_touch(string str) {
    string *words, loc, target_name, resolved;
    object target, player;
    int tattoo_pos, i;

    player = this_player();
    if(!player) return 0;

    if(!str || !sizeof(str)) {
        write("Touch what?  Syntax: touch <location or tattoo name> tattoo [target]\n"
              "Example: touch right forearm tattoo\n"
              "         touch flaming sword tattoo\n"
              "         touch right hand tattoo goblin\n");
        return 1;
    }

    words = explode(lower_case(str), " ");

    /* Find the word "tattoo" in the input */
    tattoo_pos = -1;
    for(i = 0; i < sizeof(words); i++) {
        if(words[i] == "tattoo") { tattoo_pos = i; break; }
    }

    if(tattoo_pos < 0) {
        /* Bare form: the argument is a tattoo name or location */
        resolved = resolve_location(player, str);
        if(resolved == "") return 0;
        TATTOO_D->activate_tattoo(player, resolved, 0);
        return 1;
    }

    /* Location or tattoo name is everything before "tattoo" */
    if(tattoo_pos == 0) {
        write("Touch which tattoo?  Syntax: touch <location or tattoo name> tattoo [target]\n");
        return 1;
    }
    loc = implode(words[0..(tattoo_pos - 1)], " ");
    resolved = resolve_location(player, loc);
    if(resolved != "") loc = resolved;

    /* Optional target is everything after "tattoo" */
    target_name = 0;
    if(tattoo_pos + 1 < sizeof(words)) {
        target_name = implode(words[(tattoo_pos + 1)..], " ");
    }

    /* Resolve optional target */
    target = 0;
    if(target_name) {
        target = present(target_name, environment(player));
        if(!target)
            target = find_player(target_name);
        if(!target || !living(target)) {
            write("You don't see '" + target_name + "' here.\n");
            return 1;
        }
    }

    /* Delegate to TATTOO_D; an unknown location answers
       "You have no tattoo on your <location>." as before. */
    TATTOO_D->activate_tattoo(player, loc, target);
    return 1;
}

void init() {
    add_action("cmd_touch", "touch");
}
