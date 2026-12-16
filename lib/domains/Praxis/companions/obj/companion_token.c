/* /domains/Praxis/companions/obj/companion_token.c
   Companion token (V1). Worn at the neck; marks its owner's companion.
   It is the companion's persistence: query_auto_load() stores
   ({ owner, companion file, MDC, down_until }) in the owner's normal save,
   and init_arg() brings the companion back about 2 seconds after login.
   Bound to the first player who holds it. Only the owner can give orders.
   Design: docs/plans/companion-system-design.md (approved 2026-11-19). */

#include <std.h>

inherit ARMOUR;

#define DEFAULT_COMPANION "/domains/Praxis/companions/mara"

private string __Owner;
private string __File;
private int    __Mdc;
private int    __DownUntil;
private object __Comp;

int cmd_companion(string str);
void summon_companion(object owner, int quiet);

void create() {
    ::create();
    set_name("companion token");
    set_id( ({ "token", "companion token", "brass token", "cord" }) );
    set_short("a brass companion token");
    set_long(
        "A brass disc on a leather cord, stamped with a pair of crossed\n"
        "trail markers. Whoever wears it has hired a companion, and the\n"
        "companion answers to them. Type 'help companion' for the commands.");
    set_type("necklace");
    set_limbs( ({ "head" }) );
    set_property("rifts_slot", "neck");
    set_ac(0);
    set_mass(20);
    set_value(0);
    set_prevent_drop("The token is bound to you. Use 'companion dismiss' to send your companion away.");
    __File = DEFAULT_COMPANION;
    __Mdc = -1;
}

string query_token_owner() { return __Owner; }
object query_companion() { return (__Comp && objectp(__Comp)) ? __Comp : 0; }
int query_down_until() { return __DownUntil; }

private string comp_name() {
    if(query_companion()) return (string)__Comp->query_cap_name();
    return capitalize((string)__File->query_name());
}

void init() {
    object env;

    ::init();
    env = environment(this_object());
    if(!env || env != this_player()) return;
    if(!__Owner && userp(env)) __Owner = (string)env->query_name();
    add_action("cmd_companion", "companion");
}

/* ---- persistence -------------------------------------------------------- */

mixed *query_auto_load() {
    if(query_companion()) __Mdc = (int)__Comp->query_stats("MDC");
    return ({ base_name(this_object()), ({ __Owner, __File, __Mdc, __DownUntil }) });
}

void init_arg(mixed *args) {
    if(!pointerp(args) || sizeof(args) < 4) return;
    __Owner = args[0];
    if(stringp(args[1])) __File = args[1];
    __Mdc = args[2];
    __DownUntil = args[3];
    call_out("rejoin", 2);
}

void rejoin() {
    object owner;

    owner = environment(this_object());
    if(!owner || !userp(owner) || (string)owner->query_name() != __Owner) return;
    if(__DownUntil > time()) return;
    summon_companion(owner, 0);
}

/* Called by the companion when she leaves the world. */
void companion_gone(int mdc) {
    __Mdc = mdc;
    __Comp = 0;
}

void companion_down(int until, int mdc) {
    object owner;

    __DownUntil = until;
    __Mdc = mdc;
    __Comp = 0;
    owner = environment(this_object());
    if(owner && userp(owner))
        tell_object(owner, comp_name() + " is out of the fight. She can be called again in about " +
                    ((until - time() + 59) / 60) + " minutes.\n");
}

/* If the owner's player object is destructed, never leave her behind. */
int remove() {
    if(query_companion()) __Comp->withdraw("owner_gone");
    return ::remove();
}

/* ---- summoning ---------------------------------------------------------- */

/* Another live companion bound to this owner (a second token, a stale copy). */
private int other_companion_exists() {
    object *all;
    int i;

    all = children(__File);
    for(i = 0; i < sizeof(all); i++) {
        if(!all[i] || all[i] == __Comp || !clonep(all[i])) continue;
        if((int)all[i]->query_leaving()) continue;
        if((string)all[i]->query_owner_name() == __Owner) return 1;
    }
    return 0;
}

void summon_companion(object owner, int quiet) {
    object room;

    room = environment(owner);
    if(!room) return;
    if(query_companion()) {
        if(environment(__Comp) == room) {
            if(!quiet) tell_object(owner, comp_name() + " is already here.\n");
            return;
        }
        __Comp->set_mode("follow");
        __Comp->move(room);
        tell_room(room, comp_name() + " arrives at " +
                  (string)owner->query_cap_name() + "'s call.\n", ({ __Comp }));
        return;
    }
    if(other_companion_exists()) {
        tell_object(owner, "You already have a companion with you.\n");
        return;
    }
    __Comp = new(__File);
    if(__Mdc > 0) __Comp->set_stats("MDC", __Mdc);
    __Comp->bind_companion(__Owner, this_object());
    if(__Comp->move(room)) {
        __Comp->withdraw("owner_gone");
        tell_object(owner, comp_name() + " cannot reach you here.\n");
        return;
    }
    tell_room(room, comp_name() + " arrives and falls in beside " +
              (string)owner->query_cap_name() + ".\n", ({ __Comp }));
}

/* ---- the companion command ---------------------------------------------- */

private int usage() {
    write("Usage: companion call | follow | stay | assist | attack <target> | cease | status | dismiss\n");
    return 1;
}

int cmd_companion(string str) {
    object me, target;
    string sub, arg, err;

    me = this_player();
    if(environment(this_object()) != me) return 0;
    if(!__Owner || (string)me->query_name() != __Owner) {
        write(comp_name() + " only takes orders from " +
              (__Owner ? capitalize(__Owner) : "the token's owner") + ".\n");
        return 1;
    }
    if(!str || str == "") return usage();
    if(sscanf(str, "%s %s", sub, arg) != 2) { sub = str; arg = 0; }
    sub = lower_case(sub);

    if(sub == "call") {
        if(__DownUntil > time()) {
            write(comp_name() + " is still recovering (about " +
                  ((__DownUntil - time() + 59) / 60) + " more minutes).\n");
            return 1;
        }
        summon_companion(me, 0);
        return 1;
    }
    if(!query_companion()) {
        if(__DownUntil > time())
            write(comp_name() + " is still recovering (about " +
                  ((__DownUntil - time() + 59) / 60) + " more minutes).\n");
        else
            write(comp_name() + " is not with you. Type 'companion call'.\n");
        return 1;
    }
    switch(sub) {
    case "follow":
        __Comp->set_mode("follow");
        write(comp_name() + " will follow you.\n");
        return 1;
    case "stay":
        if((int)__Comp->query_assist()) {
            __Comp->set_mode("stay");
            write(comp_name() + " will stay here. Assist is off.\n");
        } else {
            __Comp->set_mode("stay");
            write(comp_name() + " will stay here.\n");
        }
        return 1;
    case "assist":
        if(environment(__Comp) != environment(me)) {
            write(comp_name() + " is not here with you. Type 'companion call' first.\n");
            return 1;
        }
        write((string)__Comp->order_assist() + "\n");
        return 1;
    case "attack":
        if(!arg) { write("Attack what? Usage: companion attack <target>\n"); return 1; }
        if(environment(__Comp) != environment(me)) {
            write(comp_name() + " is not here with you.\n");
            return 1;
        }
        target = present(lower_case(arg), environment(me));
        err = (string)__Comp->order_attack(target);
        if(err) write(err + "\n");
        else write(comp_name() + " moves in on " + (string)target->query_cap_name() + ".\n");
        return 1;
    case "cease":
        if((int)__Comp->query_assist()) {
            __Comp->order_cease();
            write(comp_name() + " stops fighting. Assist is off.\n");
        } else {
            __Comp->order_cease();
            write(comp_name() + " stops fighting.\n");
        }
        return 1;
    case "status":
        write((string)__Comp->query_status_line() + "\n");
        return 1;
    case "dismiss":
        __Comp->withdraw("dismiss");
        write("You dismiss " + comp_name() + ". Type 'companion call' to bring her back.\n");
        return 1;
    }
    return usage();
}
