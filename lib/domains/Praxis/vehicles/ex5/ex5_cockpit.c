/* /d/Praxis/vehicles/ex5/ex5_cockpit.c
   EX-5 Behemoth -- pilot cockpit.
   Shows a HUD overlay on the room description when powered.
   ex5-20261208: add_action(fn, "", 1) passes only the text after the first word, so pilot_cmd rebuilds the whole
   command from query_verb().
   Piloting mode (owner correction 2026-12-08): the pilot types 'pilot' (or 'pilot ex-5'). While piloting, the
   pilot sees the room the EX-5 is parked in (query_long, query_short, query_exits and the contents listings
   below answer with that room for the pilot only), every direction, 'go <dir>' and 'drive <dir>' drive the EX-5,
   and the cockpit's own exit is suppressed. 'pilot', 'unpilot' or 'stop' end piloting mode. Everyone else in the
   cockpit sees the cockpit and walks normally. */

#include <std.h>
#include <rooms.h>
#include <daemons.h>

inherit ROOM;

#define EX5_D "/daemon/ex5_d"

static private mapping __directions;

void create() {
    ::create();
    set_property("light", 3);
    set_property("indoors", 1);
    set_property("no attack", 0);
    set_property("vehicle_interior", 1);
    set_property("vehicle_daemon", "/daemon/ex5_d");
    /* Directions in piloting mode, short forms mapped to exit names. */
    __directions = ([ "north" : "north", "south" : "south", "east" : "east",
                      "west" : "west", "up" : "up", "down" : "down", "d" : "down",
                      "northeast" : "northeast", "northwest" : "northwest",
                      "southeast" : "southeast", "southwest" : "southwest",
                      "n" : "north", "s" : "south", "e" : "east", "w" : "west",
                      "u" : "up", "ne" : "northeast", "nw" : "northwest",
                      "se" : "southeast", "sw" : "southwest" ]);
    set_short("EX-5 Behemoth: Cockpit");
    set_long(
        "The pilot cockpit of the EX-5 Behemoth. Every surface is screens,\n"
        "controls, and targeting systems. The pilot seat is a heavily padded\n"
        "command chair with integrated restraints. Wraparound display panels\n"
        "show external camera feeds, currently showing the chamber walls.\n\n"
        "Two secondary stations line the rear wall for weapons and navigation.\n"
        "Everything is powered down, screens dark. The silence is complete.\n\n"
        "Type 'power on' to start the EX-5.\n"
        "Type 'power off' to shut it down.\n"
        "Type 'status' for current stats.\n"
        "When powered, type 'pilot' to take the controls: you see outside and\n"
        "directions drive the EX-5. Type 'pilot' again to let go.\n"
        "Type 'fire <target>' to fire the particle beam.\n\n"
        "Exit: down to the main hull.");
    set_exits( ([
        "down" : "/domains/Praxis/vehicles/ex5/ex5_hull"
    ]) );
    set_listen("default",
        "Silence, except for a faint ticking from the cooling displays.");
    set_smell("default",
        "Plastic, metal, and the ghost of long-ago human occupation.");
    set_items( ([
        "screens" : "Wraparound display panels. Currently dark. When powered they show\n"
                     "external camera feeds from all around the EX-5.",
        "seat" : "The pilot command chair. Padded, with integrated restraints and\n"
                     "direct neural interface ports that are mercifully unplugged.",
        "controls" : "Hundreds of switches, sliders, and joystick assemblies. Most are\n"
                     "labeled in pre-Rifts technical script.",
        "targeting": "Targeting system displays at the weapons station. Dark.",
        "stations" : "Two rear stations for weapons and navigation. Functional but\n"
                     "currently dark.",
        "camera" : "External camera feeds showing the chamber walls around the EX-5.\n"
                     "Dim but functional."
    ]) );
}

/* The living asking for a description (std/user.c describe_current_room calls these on its environment). */
private object viewer() {
    object po;

    po = previous_object();
    if(po && living(po)) return po;
    return 0;
}

private object ex5_daemon() {
    object ex5d;

    ex5d = find_object(EX5_D);
    if(!ex5d) catch(ex5d = load_object(EX5_D));
    return ex5d;
}

/* The outside room when who is piloting from this cockpit, else 0. */
private object outside_for(object who) {
    object ex5d;

    if(!who || environment(who) != this_object()) return 0;
    ex5d = ex5_daemon();
    if(!ex5d || !(int)ex5d->query_piloting(who)) return 0;
    return (object)ex5d->query_exterior_room();
}

private object *hide_exterior(object *exclude) {
    object ext, ex5d;

    if(!exclude) exclude = ({});
    ex5d = ex5_daemon();
    ext = ex5d ? (object)ex5d->query_exterior() : 0;
    return ext ? exclude + ({ ext }) : exclude;
}

varargs string query_long(string str) {
    object ex5d, out;

    if(str) return ::query_long(str);
    ex5d = ex5_daemon();
    out = outside_for(viewer());
    if(ex5d && out)
        return (string)ex5d->query_hud(viewer()) + (string)out->query_long(0);
    if(ex5d && (int)ex5d->query_is_powered() &&
       this_player() && environment(this_player()) == this_object())
        return (string)ex5d->query_hud(this_player()) + ::query_long();
    return ::query_long();
}

string query_short() {
    object out;

    out = outside_for(viewer());
    if(out) return (string)out->query_short();
    return ::query_short();
}

string *query_exits() {
    object out;

    out = outside_for(viewer());
    if(out) return (string *)out->query_exits();
    return ::query_exits();
}

string describe_living_contents(object *exclude) {
    object out;

    out = outside_for(viewer());
    if(out) return (string)out->describe_living_contents(hide_exterior(exclude));
    return ::describe_living_contents(exclude);
}

string describe_item_contents(object *exclude) {
    object out;

    out = outside_for(viewer());
    if(out) return (string)out->describe_item_contents(hide_exterior(exclude));
    return ::describe_item_contents(exclude);
}

void init() {
    ::init();
    add_action("pilot_cmd", "", 1);
}

int pilot_cmd(string str) {
    object ex5d, p, tp;
    string s, v, pname, target, dir;
    int piloting;

    v = query_verb();
    if(!v || !strlen(v)) return 0;
    s = (str && strlen(str)) ? v + " " + str : v;
    s = lower_case(s);
    v = lower_case(v);
    if(v != "power" && v != "status" && v != "fire" && v != "drive" &&
       v != "pilot" && v != "unpilot" && v != "stop" && v != "go" &&
       !__directions[v]) return 0;
    ex5d = ex5_daemon();
    if(!ex5d) return 0;
    tp = this_player();
    piloting = (int)ex5d->query_piloting(tp);
    if(s == "power on") {
        if(!creatorp(tp) &&
           (int)tp->query_skill("pilot robot combat elite") <= 0 &&
           (int)tp->query_skill("pilot robot") <= 0 &&
           (int)tp->query_skill("pilot two vehicles of choice") <= 0) {
            write("You have no idea how to operate this machine.\n"
                  "Pilot Robot or Pilot Robot Combat Elite skill is required.\n");
            return 1;
        }
        ex5d->power_on(tp);
        return 1;
    }
    if(s == "power off") {
        ex5d->power_off(tp);
        if(piloting && !(int)ex5d->query_piloting(tp)) tp->describe_current_room(1);
        return 1;
    }
    if(s == "status") {
        p = (object)ex5d->query_pilot();
        pname = (p && objectp(p)) ? (string)p->query_cap_name() : "none";
        write(sprintf(
            "EX-5 Behemoth Status\n"
            "--------------------\n"
            "Power: %s\n"
            "Fuel: %d/%d\n"
            "Location: %s\n"
            "Heading: %s\n"
            "Pilot: %s%s\n"
            "Crew: %d\n",
            (int)ex5d->query_is_powered() ? "ONLINE" : "OFFLINE",
            (int)ex5d->query_fuel(), (int)ex5d->query_max_fuel(),
            (string)ex5d->query_current_room(),
            (string)ex5d->query_last_dir(),
            pname, (int)ex5d->query_piloting(p) ? " (piloting)" : "",
            sizeof((object *)ex5d->query_passengers())
        ));
        return 1;
    }
    /* Toggle piloting mode: 'pilot' or 'pilot ex-5' on, 'pilot' again, 'unpilot' or 'stop' off. */
    if(v == "pilot") {
        if(str && strlen(str) && s != "pilot ex-5" && s != "pilot ex5" &&
           s != "pilot behemoth") return 0;
        if(piloting) {
            ex5d->stop_piloting(tp);
            write("You release the EX-5's controls.\n");
            tp->describe_current_room(1);
            return 1;
        }
        if((int)ex5d->start_piloting(tp)) {
            write("You take the EX-5's controls. The wraparound screens fill with the view outside.\n");
            tp->describe_current_room(1);
        }
        return 1;
    }
    if(v == "unpilot" || (v == "stop" && piloting)) {
        if(!piloting) {
            write("You are not piloting the EX-5.\n");
            return 1;
        }
        ex5d->stop_piloting(tp);
        write("You release the EX-5's controls.\n");
        tp->describe_current_room(1);
        return 1;
    }
    if(!(int)ex5d->query_is_powered()) return 0;
    if(v == "fire") {
        target = (str && strlen(str)) ? lower_case(str) : "";
        ex5d->fire_weapon(tp, target);
        return 1;
    }
    if(v == "drive") {
        if(!piloting) {
            write("You are not piloting. Type 'pilot' to take the controls.\n");
            return 1;
        }
        if(!str || !strlen(str)) {
            write("Drive which direction?\n");
            return 1;
        }
        dir = lower_case(str);
        if(__directions[dir]) dir = __directions[dir];
        ex5d->pilot_move(tp, dir);
        return 1;
    }
    /* Outside piloting mode, directions and 'go' are normal movement (down is the ladder). */
    if(!piloting) return 0;
    if(v == "go") {
        if(!str || !strlen(str)) {
            write("Drive which direction?\n");
            return 1;
        }
        dir = lower_case(str);
        if(__directions[dir]) dir = __directions[dir];
        ex5d->pilot_move(tp, dir);
        return 1;
    }
    if(__directions[s]) {
        ex5d->pilot_move(tp, __directions[s]);
        return 1;
    }
    return 0;
}

void reset() {
    ::reset();
}
