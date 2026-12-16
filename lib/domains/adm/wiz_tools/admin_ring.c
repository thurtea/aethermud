/* /domains/adm/wiz_tools/admin_ring.c
   adminring-20261130 (owner decisions 2026-11-30, design worktrees/adminring-20261130/docs/design.md, Option A).
   An admin (arch or head arch) who carries this ring keeps the real tools of the admin position, but bound to the
   ring: they are not listed in the inventory, weigh nothing and cannot be dropped. Every tool verb, rank check and
   has_wiz_tool() keeps working because the real tool objects are still in the inventory, and the login re-grant
   (secure/daemon/wiztools.c restore_missing) finds them and grants nothing.
   The tool set is WIZTOOLS_D->tools_for_position() of the holder's position (skill_slip is never added).
   Active while carried. When the ring leaves the admin, or the holder is no longer an admin, each tool is given
   back its short and mass. Get it with: clone /domains/adm/wiz_tools/admin_ring */

#include <std.h>
#include <daemons.h>
#include <move.h>

inherit "/std/armour";

#define TOOL_DIR "/domains/adm/wiz_tools/"
#define BOUND_MSG "It is bound to your ring."
#define AFTER_MSG "Staff tools cannot be dropped."

static object __Holder;
static mapping __Saved;          /* tool -> ({ short, mass }) */

void bind_tools(object who);
void unbind_tools();
int cmd_ring(string str);
static int hidden_short();

void create() {
    ::create();
    set_name("ring");
    set_id( ({ "ring", "admin ring", "wizard ring", "ring of tools" }) );
    set_short("a ring of dark iron set with a pale stone");
    set_long(
        "A heavy band of dark iron set with a pale, clouded stone. For an admin it holds the\n"
        "staff tools, so they need not be carried in the hand. Type 'ring' to see them.\n");
    set_type("ring");
    set_limbs( ({ ({ "left hand", "right hand" }) }) );
    set_ac(0);
    set_property("rifts_slot", "finger");
    set_mass(5);
    set_value(0);
    __Saved = ([]);
    set_heart_beat(1);
}

mixed *query_auto_load() {
    return ({ base_name(this_object()), ({}) });
}

void init() {
    ::init();
    if(environment(this_object()) != this_player()) return;
    add_action("cmd_ring", "ring");
    bind_tools(this_player());
}

/* A bound tool is not listed: cmds/mortal/_inventory.c lists only objects whose short is set. */
static int hidden_short() { return 0; }

private string *tool_set(object who) {
    string pos;

    if(!who || !admin_wizp(who)) return ({});
    pos = (string)who->query_position();
    return (string *)WIZTOOLS_D->tools_for_position(pos) - ({ "skill_slip" });
}

private void sheathe(object t) {
    t->set_short((: hidden_short :));
    t->set_prevent_drop(BOUND_MSG);
    t->set_property("ring_bound", file_name(this_object()));
}

/* A tool already carried: its weight leaves the holder's encumbrance. */
private void bind_one(object who, object t) {
    int m;

    if(!t || __Saved[t]) return;
    m = (int)t->query_mass();
    __Saved[t] = ({ (string)t->query_short(), m });
    if(m > 0 && environment(t) == who) who->add_encumbrance(-m);
    t->set_mass(0);
    sheathe(t);
}

/* Sheathes every tool of the holder's admin set; a missing one is cloned straight into the inventory. */
void bind_tools(object who) {
    string *want;
    object *inv;
    object t;
    mixed *sv;
    int i, j, found, n;

    if(!who || environment(this_object()) != who || !living(who)) return;
    if(__Holder && __Holder != who) unbind_tools();
    want = tool_set(who);
    if(!sizeof(want)) { if(__Holder) unbind_tools(); return; }
    __Holder = who;
    inv = all_inventory(who);
    n = 0;
    for(i = 0; i < sizeof(want); i++) {
        found = 0;
        for(j = 0; j < sizeof(inv); j++) {
            if(!inv[j] || base_name(inv[j]) != TOOL_DIR + want[i]) continue;
            if(found) {
                /* adminring run suite-20261130-105825-1a0842 R04: at login the ring can load before the saved tools
                   and clone a set, then the saved set arrives too. Exactly one of each tool is kept. A bound extra
                   weighs nothing; a free one takes its weight with it when it is removed (std/Object.c remove). */
                if(__Saved[inv[j]]) map_delete(__Saved, inv[j]);
                inv[j]->remove();
                if(inv[j]) destruct(inv[j]);
                continue;
            }
            if(!__Saved[inv[j]]) { bind_one(who, inv[j]); n++; }
            found = 1;
        }
        if(found) continue;
        /* A missing tool: weightless before it moves in, so a weak admin can always take it. */
        t = clone_object(TOOL_DIR + want[i]);
        if(!t) continue;
        sv = ({ (string)t->query_short(), (int)t->query_mass() });
        t->set_mass(0);
        if((int)t->move(who) != MOVE_OK) { t->remove(); if(t) destruct(t); continue; }
        __Saved[t] = sv;
        sheathe(t);
        n++;
    }
    if(n) catch(log_file("adm/adminring", sprintf("%s %s: %d tool(s) bound\n", ctime(time()),
        (string)who->query_name(), n)));
}

/* Gives every bound tool back its short and mass. Tools stay where they are. */
void unbind_tools() {
    object *ts;
    object t, env;
    mixed *v;
    int i, n;

    if(!mapp(__Saved)) { __Saved = ([]); __Holder = 0; return; }
    ts = keys(__Saved);
    n = 0;
    for(i = 0; i < sizeof(ts); i++) {
        t = ts[i];
        v = __Saved[t];
        if(!t || !pointerp(v)) continue;
        if(stringp(v[0])) t->set_short(v[0]);
        t->set_mass(v[1]);
        env = environment(t);
        if(env && v[1] > 0) env->add_encumbrance(v[1]);
        t->set_prevent_drop(AFTER_MSG);
        t->remove_property("ring_bound");
        n++;
    }
    if(n && __Holder) catch(log_file("adm/adminring", sprintf("%s %s: %d tool(s) unbound\n", ctime(time()),
        (string)__Holder->query_name(), n)));
    __Saved = ([]);
    __Holder = 0;
}

void heart_beat() {
    object env;

    env = environment(this_object());
    if(__Holder && (env != __Holder || !admin_wizp(__Holder))) unbind_tools();
    if(env && living(env) && admin_wizp(env)) bind_tools(env);
}

int remove() {
    unbind_tools();
    return ::remove();
}

int cmd_ring(string str) {
    object *ts;
    string out;
    int i;

    if(str && str != "") return 0;
    if(!admin_wizp(this_player())) {
        write("The ring does nothing for you.\n");
        return 1;
    }
    bind_tools(this_player());
    ts = filter(keys(__Saved), (: objectp($1) :));
    if(!sizeof(ts)) { write("The ring holds no tools.\n"); return 1; }
    out = "Bound to your ring:\n";
    for(i = 0; i < sizeof(ts); i++)
        out += "  " + replace_string(explode(base_name(ts[i]), "/")[<1], "_", " ") + "\n";
    out += "Their commands work as usual: promote, demote, dominate, review, build, clone, purge,\n"
           "the creation commands, tool, rptool and inscribe. Drop the ring to carry the tools again.\n";
    write(out);
    return 1;
}
