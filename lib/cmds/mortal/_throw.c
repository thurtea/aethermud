/* /cmds/mortal/_throw.c
   grenades-20261208 (owner 2026-12-08, N2 Q1-Q9).
   Syntax: throw <grenade> at <target>
           throw <smoke grenade>
   One room is one blast: the named target takes the full roll, every other
   living in the room that the thrower's own ok_to_kill() accepts takes half
   (rounded down, at least 1 M.D.). The thrower is never hurt. Refused in a
   "no attack" room. Damage goes through RIFTS_COMBAT_D->apply_blast_damage:
   Mega-Damage, never parried or dodged, no P.S. bonus. A smoke grenade leaves
   a smoke cloud in the room for 60 seconds (-5 to strike with ranged weapons,
   see daemon/rifts_combat.c). In combat a throw takes one attack. */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

#define SMOKE_CLOUD "/domains/Praxis/equipment/grenades/smoke_cloud"

private int roll_blast(object gren) {
    string dice;
    int num, sides, i, total;

    dice = (string)gren->query_property("blast_damage");
    if(!dice || sscanf(dice, "%dd%d", num, sides) != 2) return 0;
    if(num < 1 || sides < 1) return 0;
    total = 0;
    for(i = 0; i < num; i++) total += random(sides) + 1;
    return total;
}

private void use_up(object gren) {
    if(gren) gren->remove();
    if(gren) destruct(gren);
}

private int throw_smoke(object me, object env, object gren) {
    object cloud;

    if(sizeof((object *)me->query_attackers()) > 0 &&
       !(int)RIFTS_COMBAT_D->use_power_action(me)) {
        write("You have no actions left this melee round.\n");
        return 1;
    }
    use_up(gren);
    message("my_action", "You pull the pin and toss the smoke grenade. "
        "Thick grey smoke fills the area.", me);
    message("other_action", (string)me->query_cap_name() +
        " tosses a smoke grenade. Thick grey smoke fills the area.", env, ({ me }));
    cloud = present("rifts_smoke_cloud", env);
    if(cloud) cloud->refresh_smoke();
    else {
        cloud = clone_object(SMOKE_CLOUD);
        if(cloud) cloud->move(env);
    }
    return 1;
}

int cmd_throw(string str) {
    object me, env, gren, target, ob;
    object *inv, *hit;
    string what, who, gname;
    int i, md, dmg;

    me = this_player();
    if(!me || !(env = environment(me))) return 0;
    if(!str || !strlen(str)) {
        write("Throw what?  Syntax: throw <grenade> at <target>\n");
        return 1;
    }
    if(me->query_ghost()) {
        notify_fail("The dead cannot fight.\n");
        return 0;
    }
    if(env->query_property("no attack")) {
        write("Greater powers prevent violence here.\n");
        return 1;
    }
    str = lower_case(str);
    if(sscanf(str, "%s at %s", what, who) != 2) {
        what = str;
        who = 0;
    }
    gren = present(what, me);
    if(!gren || !(int)gren->query_property("explosive")) {
        write("You are not carrying a grenade called that.\n");
        return 1;
    }
    if((int)gren->query_property("smoke_effect"))
        return throw_smoke(me, env, gren);

    if(!who || !strlen(who)) {
        write("Throw it at whom?  Syntax: throw <grenade> at <target>\n");
        return 1;
    }
    target = present(who, env);
    if(!target) {
        write("You don't see that here.\n");
        return 1;
    }
    if(target == me) {
        write("Throw it at yourself?\n");
        return 1;
    }
    if(!living(target)) {
        write("That is not a living target.\n");
        return 1;
    }
    if(!(int)me->ok_to_kill(target)) {
        write("You cannot attack " + (string)target->query_cap_name() + ".\n");
        return 1;
    }
    md = roll_blast(gren);
    if(md < 1) {
        write("That grenade is a dud.\n");
        return 1;
    }
    if(sizeof((object *)me->query_attackers()) > 0 &&
       !(int)RIFTS_COMBAT_D->use_power_action(me)) {
        write("You have no actions left this melee round.\n");
        return 1;
    }

    /* Victims are chosen before any damage, so a death mid-blast changes nothing. */
    hit = ({ target });
    inv = all_inventory(env);
    for(i = 0; i < sizeof(inv); i++) {
        ob = inv[i];
        if(!ob || ob == me || ob == target || !living(ob)) continue;
        if((int)ob->query_ghost()) continue;
        if(!(int)me->ok_to_kill(ob)) continue;
        hit += ({ ob });
    }

    gname = (string)gren->query_short();
    use_up(gren);
    message("my_action", "You pull the pin and throw " + gname + " at " +
        (string)target->query_cap_name() + "!", me);
    message("other_action", (string)me->query_cap_name() + " throws " + gname +
        " at " + (string)target->query_cap_name() + "!", env, ({ me }));
    message("environment", "The grenade explodes!", env);

    for(i = 0; i < sizeof(hit); i++) {
        ob = hit[i];
        if(!ob || environment(ob) != env) continue;
        if(ob == target) dmg = md;
        else {
            dmg = md / 2;
            if(dmg < 1) dmg = 1;
        }
        RIFTS_COMBAT_D->apply_blast_damage(me, ob, dmg);
        if(ob && environment(ob) == env && !userp(ob) && living(ob) &&
           !(int)ob->query_ghost())
            ob->kill_ob(me, 0);
    }
    return 1;
}

void help() {
    message("help",
        "Syntax: throw <grenade> at <target>\n"
        "        throw smoke\n\n"
        "Throw a grenade. The blast fills the room: the target takes the full\n"
        "damage and everyone else you could attack takes half. You are never\n"
        "hurt by your own grenade. A smoke grenade needs no target; it fills\n"
        "the room with smoke for a minute (-5 to strike with ranged weapons).\n"
        "In combat a throw takes one attack.\n\n"
        "See also: shoot, kill, wield",
        this_player());
}
