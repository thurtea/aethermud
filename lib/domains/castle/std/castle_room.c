/* /domains/castle/std/castle_room.c
   castle-20261126: shared room for the Wizard's Castle, a staff-only original AetherMUD area
   (docs/plans/wizards-castle-design.md, docs/owner-decisions.md C1-C5).

   A castle room inherits this file instead of ROOM and adds plain data calls in create(),
   after set_exits():
     set_secret_exit(thing, dir, dest, found_text)
         'search <thing>' opens exit <dir> to <dest> for the whole room until the next reset.
     set_locked_exit(dir, dest, key_id, locked_text)
         exit <dir> lets a player through only while they carry an object answering id(key_id).
     set_trigger(verb, arg, text, secret_thing)
         typing '<verb> <arg>' shows <text>; with a secret_thing ("" for none) it also opens
         that secret exit.
   Staff only: receive_objects() refuses any interactive player who is not creatorp(), so a
   mortal stays in the room they came from. NPCs and objects may enter.
   Rooms unload normally (std/clean_up.c); nothing here keeps a room loaded.
   Only (: local_function :) pointers are used. */

#include <std.h>

inherit ROOM;

#define DIRS ({ "north", "south", "east", "west", "up", "down", "out", \
                "northeast", "northwest", "southeast", "southwest" })
#define WARD "A ward of the Wizard's Castle turns you back. The castle is for staff only."

private mapping __Secrets;   /* thing : ({ dir, dest, found text }) */
private string *__Open;      /* secret exits opened since the last reset */
private mapping __Locks;     /* dir : ({ key id, locked text }) */
private mapping __Triggers;  /* "verb arg" : ({ text, secret thing }) */
private string *__Verbs;

int castle_search(string what);
int castle_lock(string dir);
int castle_trigger(string str);
int open_secret(string thing, object who);

void create() {
    __Secrets = ([]);
    __Open = ({});
    __Locks = ([]);
    __Triggers = ([]);
    __Verbs = ({});
    ::create();
}

void reset() {
    int i;

    ::reset();
    if(!__Open) __Open = ({});
    for(i = 0; i < sizeof(__Open); i++) remove_exit(__Open[i]);
    __Open = ({});
}

void init() {
    int i;

    ::init();
    if(!__Verbs) return;
    for(i = 0; i < sizeof(__Verbs); i++) add_action("castle_trigger", __Verbs[i]);
}

int query_castle_room() { return 1; }

varargs int receive_objects(object ob) {
    if(!ob) ob = previous_object();
    if(ob && userp(ob) && !creatorp(ob)) {
        message("system", WARD, ob);
        return 0;
    }
    return ::receive_objects(ob);
}

/* ------------------------------------------------------------------ data calls */

void set_secret_exit(string thing, string dir, string dest, string found) {
    if(!stringp(thing) || !stringp(dir) || !stringp(dest)) return;
    if(member_array(dir, DIRS) == -1) return;
    if(!stringp(found) || !sizeof(found)) found = "You find a hidden way " + dir + ".";
    __Secrets[thing] = ({ dir, dest, found });
    set_search(thing, (: castle_search :));
}

void set_locked_exit(string dir, string dest, string key_id, string locked) {
    if(!stringp(dir) || !stringp(dest) || !stringp(key_id)) return;
    if(!stringp(locked) || !sizeof(locked)) locked = "The way " + dir + " is locked.";
    __Locks[dir] = ({ key_id, locked });
    add_exit(dir, dest, (: castle_lock :));
}

void set_trigger(string verb, string arg, string text, string thing) {
    if(!stringp(verb) || !sizeof(verb) || !stringp(text)) return;
    if(!stringp(arg)) arg = "";
    if(!stringp(thing)) thing = "";
    __Triggers[verb + " " + arg] = ({ text, thing });
    if(member_array(verb, __Verbs) == -1) __Verbs += ({ verb });
}

string *query_secret_things() { return keys(__Secrets); }
string *query_open_secrets() { return __Open + ({}); }
string *query_locked_exits() { return keys(__Locks); }

/* ------------------------------------------------------------------ behaviour */

int open_secret(string thing, object who) {
    mixed *s;

    if(!who || !(s = __Secrets[thing])) return 0;
    if(member_array(s[0], query_exits()) != -1) {
        message("my_action", "The way " + s[0] + " is already open.", who);
        return 1;
    }
    add_exit(s[0], s[1]);
    __Open += ({ s[0] });
    message("my_action", s[2], who);
    message("other_action", (string)who->query_cap_name() + " finds a hidden way " + s[0] + ".",
      this_object(), ({ who }));
    return 1;
}

int castle_search(string what) {
    return open_secret(what, this_player());
}

int castle_lock(string dir) {
    mixed *l;

    if(!(l = __Locks[dir])) return 1;
    if(present(l[0], this_player())) {
        message("my_action", "You unlock the way " + dir + " and pass through.", this_player());
        return 1;
    }
    message("my_action", l[1], this_player());
    return 0;
}

int castle_trigger(string str) {
    mixed *t;

    t = __Triggers[query_verb() + " " + (str ? str : "")];
    if(!t) return 0;
    message("my_action", t[0], this_player());
    message("other_action", (string)this_player()->query_cap_name() + " tries something here.",
      this_object(), ({ this_player() }));
    if(t[1] != "") open_secret(t[1], this_player());
    return 1;
}
