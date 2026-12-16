/* /std/companion.c
   Companion base (V1 hireling): follows its owner, stays when told, attacks
   only a target the owner names, stops on command. With the assist order on,
   she also joins whatever NPC her owner is fighting in the same room, until
   cease, stay, dismissal or a knockout turns assist off. It never picks
   unrelated targets, never loots and never leaves its owner's control. Persistence
   lives in the owner's companion token (/domains/Praxis/companions/obj/
   companion_token.c); this object is removed whenever the owner is gone.
   Design: docs/plans/companion-system-design.md (approved 2026-11-19). */

#include <std.h>
#include <move.h>

inherit MONSTER;

#define DOWN_SECONDS 600

private string __OwnerName;
private string __Mode;
private object __Target;
private object __Token;
private int    __Leaving;
private int    __Assist;

void withdraw(string why);
void knocked_out();
void arm_companion();
string order_attack(object target);

void create() {
    ::create();
    __Mode = "follow";
    set_aggressive(0);
    set_moving(0);
    set_property("is_companion", 1);
    /* Her MDC pool stands in for her armor (V1); see the design doc. */
    set_property("mdc_creature", 1);
}

/* ---- ownership ---------------------------------------------------------- */

void bind_companion(string owner, object token) {
    __OwnerName = owner;
    __Token = token;
    set_heart_beat(1);
    call_out("arm_companion", 1);
}

string query_owner_name() { return __OwnerName; }
object query_owner_ob() { return __OwnerName ? find_player(__OwnerName) : 0; }
object query_token() { return __Token; }
string query_mode() { return __Mode; }
object query_target() { return (__Target && objectp(__Target)) ? __Target : 0; }
int query_leaving() { return __Leaving; }
int query_assist() { return __Assist; }

/* Staying put cancels assist: she only assists at her owner's side. */
void set_mode(string m) {
    if(m == "follow" || m == "stay") __Mode = m;
    if(m == "stay") __Assist = 0;
}

/* Players (other than staff) can never attack a companion: ok_to_kill()
   in std/living/combat.c refuses targets whose is_invincible() is true. */
int is_invincible() {
    object a;

    a = previous_object();
    if(a && userp(a) && !creatorp(a)) return 1;
    return 0;
}

int test_heart() {
    if(__OwnerName && !__Leaving) return 1;
    return ::test_heart();
}

/* Subclasses override to hand the companion its weapon. */
void arm_companion() { }

/* ---- orders (called by the token, which has already checked the owner) -- */

/* Returns 0 on success, otherwise the reason it was refused. */
string order_attack(object target) {
    object owner, room;

    owner = query_owner_ob();
    room = environment(this_object());
    if(!target || !living(target)) return "There is no such target here.";
    if(!room || environment(target) != room)
        return query_cap_name() + " is not where that target is.";
    if(target == owner || target == this_object())
        return query_cap_name() + " gives you a long look and does not move.";
    if(userp(target))
        return query_cap_name() + " will not attack other players.";
    if((int)target->query_property("is_companion"))
        return query_cap_name() + " will not attack another companion.";
    if(room->query_property("no attack"))
        return "Fighting is not possible here.";
    if(!kill_ob(target, 0))
        return query_cap_name() + " cannot attack " +
               (string)target->query_cap_name() + ".";
    __Target = target;
    return 0;
}

/* ---- assist ------------------------------------------------------------ */

/* The first NPC in the owner's own attack list (current target first) that
   is in her room and that order_attack() accepts. Only her owner's actual
   opponents are considered, never anything else in the room; players and
   companions are skipped, and order_attack() keeps its refusals (no-attack
   rooms, invincible targets). Returns the target engaged, or 0. */
private object assist_engage(object owner) {
    object room, *opp;
    int i;

    room = environment(this_object());
    if(!owner || !room || environment(owner) != room) return 0;
    opp = (object *)owner->query_attackers();
    if(!opp) return 0;
    for(i = 0; i < sizeof(opp); i++) {
        if(!opp[i] || !objectp(opp[i]) || !living(opp[i])) continue;
        if(opp[i] == this_object() || opp[i] == owner) continue;
        if(environment(opp[i]) != room) continue;
        if(userp(opp[i]) || (int)opp[i]->query_property("is_companion")) continue;
        if(!order_attack(opp[i])) return opp[i];
    }
    return 0;
}

/* Turn assist on (also puts her in follow mode). Returns a line for the
   owner describing what happened. */
string order_assist() {
    object owner, t;

    owner = query_owner_ob();
    __Assist = 1;
    __Mode = "follow";
    if(!owner) return query_cap_name() + " will join your fights.";
    if(sizeof((object *)query_attackers()) && query_target())
        return query_cap_name() + " will join your fights. She is already fighting " +
               (string)__Target->query_cap_name() + ".";
    t = assist_engage(owner);
    if(t) {
        tell_room(environment(this_object()), query_cap_name() + " joins " +
                  (string)owner->query_cap_name() + "'s fight against " +
                  (string)t->query_cap_name() + ".\n", ({ this_object(), owner }));
        return query_cap_name() + " joins your fight against " +
               (string)t->query_cap_name() + ". She will keep joining your fights.";
    }
    if(sizeof((object *)owner->query_attackers()))
        return query_cap_name() + " will join your fights, but not this one " +
               "(she does not fight players or companions, or fighting is not possible here).";
    return query_cap_name() + " will join your fights. You are not fighting anything right now.";
}

/* Stop fighting. NM3 makes an attacker re-engage its victim every round
   (continue_attack), so she also takes herself off the lists of those
   fighting her: a mutual disengage. An aggressive monster that attacks
   again on its own will still find her defending herself. */
void order_cease() {
    object *att;
    int i;

    __Target = 0;
    __Assist = 0;
    att = (object *)query_attackers();
    if(!att) att = ({});
    for(i = 0; i < sizeof(att); i++) {
        if(!att[i] || !objectp(att[i]) || userp(att[i])) continue;
        att[i]->set_attackers((object *)att[i]->query_attackers() - ({ this_object() }));
    }
    cease_all_attacks();
    stop_hunting();
}

string query_status_line() {
    string s;
    object room;

    s = query_cap_name() + ": " + query_stats("MDC") + "/" +
        query_stats("max_MDC") + " MDC, " +
        (__Mode == "stay" ? "staying put" : "following you") +
        (__Assist ? ", assist ON (joins your fights)" : ", assist off");
    if(query_target())
        s += ", attacking " + (string)__Target->query_cap_name();
    room = environment(this_object());
    if(room && query_owner_ob() && environment(query_owner_ob()) != room)
        s += ". She is at: " + (string)room->query_short();
    return s + ".";
}

/* ---- leaving the world -------------------------------------------------- */

/* Writes her state to the token and removes her (and her gear) cleanly.
   why: "dismiss", "owner_gone" or "down". */
void withdraw(string why) {
    object room, *inv;
    int i, mdc;

    if(__Leaving) return;
    __Leaving = 1;
    __Assist = 0;
    room = environment(this_object());
    mdc = query_stats("MDC");
    cease_all_attacks();
    if(__Token && objectp(__Token)) {
        if(why == "down")
            __Token->companion_down(time() + DOWN_SECONDS,
                                    query_stats("max_MDC") / 2);
        else
            __Token->companion_gone(mdc);
    }
    if(room) {
        if(why == "dismiss")
            tell_room(room, query_cap_name() + " nods and heads off on her own business.\n",
                      ({ this_object() }));
        else if(why == "down")
            tell_room(room, query_cap_name() + " is knocked out and is pulled back to safety.\n",
                      ({ this_object() }));
        else
            tell_room(room, query_cap_name() + " slips away.\n", ({ this_object() }));
    }
    inv = all_inventory(this_object());
    for(i = 0; i < sizeof(inv); i++)
        if(inv[i] && !inv[i]->remove()) destruct(inv[i]);
    remove();
}

void knocked_out() { withdraw("down"); }

/* Death never leaves a corpse or loot: she is knocked out instead. Kill
   rewards in monster::die() are skipped, so nobody gains XP from it. */
void die(object ob) { knocked_out(); }

/* ---- heart beat: watch the owner, follow ------------------------------- */

private void follow_owner(object owner) {
    object to, from;

    to = environment(owner);
    from = environment(this_object());
    if(!to || to == from) return;
    if(move(to) != MOVE_OK) {
        __Mode = "stay";
        __Assist = 0;
        tell_object(owner, query_cap_name() + " cannot follow you there; she waits (assist is off).\n");
        return;
    }
    if(from)
        tell_room(from, query_cap_name() + " leaves, following " +
                  (string)owner->query_cap_name() + ".\n");
    tell_room(to, query_cap_name() + " arrives, following " +
              (string)owner->query_cap_name() + ".\n", ({ this_object() }));
}

void heart_beat() {
    object owner, t;

    ::heart_beat();
    if(__Leaving) return;
    /* Knocked out: MDC pool gone (MD hits) or HP gone (SDC hits reach
       SDC then HP; the combat daemon only marks her unconscious). */
    if(query_stats("MDC") <= 0 ||
       (query_stats("max_rifts_hp") > 0 && query_stats("rifts_hp") <= 0)) {
        knocked_out();
        return;
    }
    owner = query_owner_ob();
    if(!owner || !interactive(owner)) {
        withdraw("owner_gone");
        return;
    }
    if(__Target && (!objectp(__Target) ||
       environment(__Target) != environment(this_object())))
        __Target = 0;
    if(__Assist && !sizeof((object *)query_attackers())) {
        t = assist_engage(owner);
        if(t) {
            tell_room(environment(this_object()), query_cap_name() + " joins " +
                      (string)owner->query_cap_name() + "'s fight against " +
                      (string)t->query_cap_name() + ".\n", ({ this_object() }));
            return;
        }
    }
    if(sizeof((object *)query_attackers())) return;
    if(__Mode == "follow") follow_owner(owner);
}
