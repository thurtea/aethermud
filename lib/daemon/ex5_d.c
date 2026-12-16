/* /daemon/ex5_d.c
   EX-5 Behemoth control daemon.
   Tracks current position, power state, pilot, and movement of the EX-5.
   ex5-20261208: only the pilot drives, fires or powers off; a qualified crew member takes over when the pilot is
   gone; set_location() keeps the hull exit and the exterior object (ex5_exterior.c) wherever the EX-5 is parked;
   the particle beam refuses "no attack" rooms and player targets (owner 2026-12-08).
   Piloting mode (owner correction 2026-12-08): the pilot types 'pilot' in the cockpit; while piloting the cockpit
   shows the outside room and every direction drives. The flag lives here and ends on power off, on a takeover or
   when the pilot leaves the cockpit. */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

#define EX5_HULL     "/domains/Praxis/vehicles/ex5/ex5_hull"
#define EX5_COCKPIT  "/domains/Praxis/vehicles/ex5/ex5_cockpit"
#define EX5_FWDBAY   "/domains/Praxis/vehicles/ex5/ex5_forward_bay"
#define EX5_QUARTERS "/domains/Praxis/vehicles/ex5/ex5_crew_quarters"
#define EX5_PORTSIDE "/domains/Praxis/vehicles/ex5/ex5_portside"
#define EX5_CARGO    "/domains/Praxis/vehicles/ex5/ex5_cargo"
#define EX5_START    "/domains/Praxis/areas/splynn/splynn_underground"
#define EX5_EXTERIOR "/domains/Praxis/vehicles/ex5/ex5_exterior"

private string  current_room;
private int     is_powered;
private object  pilot;
private int     fuel;
private int     max_fuel;
private string  last_dir;
private int     last_fire_time;
/* defaults1-20261201 (owner decision N9, 2026-12-01): a real hull M.D.C. pool.
   guide1-20261201: 500, the main body of the reference guide's Behemoth Explorer robot (no longer a placeholder).
   Nothing in the lib damages the EX-5 yet; damage_hull() and repair_hull() are the entry points. The pool lives in
   this daemon and starts full at every boot. */
#define EX5_MAX_HULL_MDC 500
private int     hull_mdc;
private int     hull_locked;
private int     hull_pin;
private object  exterior;
private int     piloting;

void ensure_exterior();

#define WEAPON_COOLDOWN 5
#define PARTICLE_BEAM   "EX-5 particle beam"

void create() {
    ::create();
    current_room   = EX5_START;
    is_powered     = 0;
    pilot          = 0;
    fuel           = 50;
    max_fuel       = 50;
    last_dir       = "none";
    last_fire_time = 0;
    hull_mdc       = EX5_MAX_HULL_MDC;
    hull_locked    = 0;
    hull_pin       = 0;
    exterior       = 0;
    piloting       = 0;
    call_out("ensure_exterior", 2);
}

/* ex5-20261208: the visible, boardable EX-5 in the room where it is parked. Adopts a clone left by an earlier
   daemon load, destructs any extra clones, and re-creates it if its room was cleaned up. */
void ensure_exterior() {
    object room;
    object *obs;
    int i;

    if(!exterior || !objectp(exterior)) {
        exterior = 0;
        obs = children(EX5_EXTERIOR);
        i = sizeof(obs);
        while(i--) {
            if(!obs[i] || !clonep(obs[i])) continue;
            if(!exterior) exterior = obs[i];
            else destruct(obs[i]);
        }
    }
    room = find_object(current_room);
    if(!room) catch(room = load_object(current_room));
    if(!room) return;
    if(!exterior) catch(exterior = new(EX5_EXTERIOR));
    if(!exterior) return;
    if(environment(exterior) != room) exterior->move(room);
}

/* Called by ex5_exterior.c remove() (for example when its room cleans up). */
void exterior_removed() {
    exterior = 0;
    remove_call_out("ensure_exterior");
    call_out("ensure_exterior", 2);
}

object query_exterior() { return exterior; }
object query_exterior_room() {
    object room;

    room = find_object(current_room);
    if(!room) catch(room = load_object(current_room));
    return room;
}

/* Point the hull's 'out' (and the other interior rooms' 'out', when loaded) at the EX-5's location. */
void sync_exits() {
    object hull, fwd, qtr, pside, cargo;

    hull  = find_object(EX5_HULL);
    if(!hull) catch(hull = load_object(EX5_HULL));
    fwd   = find_object(EX5_FWDBAY);
    qtr   = find_object(EX5_QUARTERS);
    pside = find_object(EX5_PORTSIDE);
    cargo = find_object(EX5_CARGO);
    if(hull)  hull->add_exit("out",  current_room);
    if(fwd)   fwd->add_exit("out",   current_room);
    if(qtr)   qtr->add_exit("out",   current_room);
    if(pside) pside->add_exit("out", current_room);
    if(cargo) cargo->add_exit("out", current_room);
}

private void set_location(string path) {
    current_room = path;
    sync_exits();
    ensure_exterior();
}

/* Staff test pad: park the EX-5 at path (must be an EX-5 accessible room). */
int relocate(string path) {
    object room;

    if(!path || !strlen(path)) return 0;
    room = find_object(path);
    if(!room) catch(room = load_object(path));
    if(!room) return 0;
    if(!(int)room->query_property("vehicle_accessible") &&
       !(int)room->query_property("ex5_accessible")) return 0;
    set_location(path);
    return 1;
}

/* The pilot is gone when unset, logged out, or no longer in the cockpit. */
int query_pilot_absent() {
    if(!pilot || !objectp(pilot)) return 1;
    if(environment(pilot) != find_object(EX5_COCKPIT)) return 1;
    return 0;
}

/* True only for the pilot, in the cockpit, of a powered EX-5, in piloting mode. */
int query_piloting(object who) {
    if(!piloting) return 0;
    if(!is_powered || query_pilot_absent()) {
        piloting = 0;
        return 0;
    }
    return (who && who == pilot);
}

private int check_pilot(object who) {
    if(!who) return 0;
    if(pilot && objectp(pilot) && who == pilot && !query_pilot_absent()) return 1;
    if(query_pilot_absent())
        write("No one is at the controls. Type 'power on' to take over.\n");
    else
        write("Only the pilot, " + (string)pilot->query_cap_name() +
              ", can operate the EX-5.\n");
    return 0;
}

int start_piloting(object who) {
    if(!is_powered) {
        write("The EX-5 is not powered. Type 'power on' first.\n");
        return 0;
    }
    if(!check_pilot(who)) return 0;
    piloting = 1;
    return 1;
}

void stop_piloting(object who) {
    if(who && who == pilot) piloting = 0;
}

int query_hull_mdc()     { return hull_mdc; }
int query_max_hull_mdc() { return EX5_MAX_HULL_MDC; }
int damage_hull(int n) {
    if(n > 0) hull_mdc -= n;
    if(hull_mdc < 0) hull_mdc = 0;
    return hull_mdc;
}
int repair_hull(int n) {
    if(n > 0) hull_mdc += n;
    if(hull_mdc > EX5_MAX_HULL_MDC) hull_mdc = EX5_MAX_HULL_MDC;
    return hull_mdc;
}

int query_hull_locked() { return hull_locked; }

int try_unlock_hull(int pin) {
    if(!hull_locked) return 1;
    if(pin == hull_pin) {
        hull_locked = 0;
        return 1;
    }
    return 0;
}

void lock_hull(int pin) {
    if(pin < 0 || pin > 9999) return;
    hull_pin = pin;
    hull_locked = 1;
}

string query_current_room() { return current_room; }
int    query_is_powered()   { return is_powered; }
object query_pilot()        { return pilot; }
int    query_fuel()         { return fuel; }
int    query_max_fuel()     { return max_fuel; }
string query_last_dir()     { return last_dir; }

void set_fuel(int v)            { fuel = v; }
void set_current_room(string s) { if(s && strlen(s)) set_location(s); }

object *query_passengers() {
    object hull, fwd, qtr, cpit, pside, cargo;
    object *pass, *inv;
    int i;

    pass  = ({});
    hull  = find_object(EX5_HULL);
    fwd   = find_object(EX5_FWDBAY);
    qtr   = find_object(EX5_QUARTERS);
    cpit  = find_object(EX5_COCKPIT);
    pside = find_object(EX5_PORTSIDE);
    cargo = find_object(EX5_CARGO);
    if(hull) {
        inv = all_inventory(hull);
        i   = sizeof(inv);
        while(i--) if(living(inv[i])) pass += ({ inv[i] });
    }
    if(fwd) {
        inv = all_inventory(fwd);
        i   = sizeof(inv);
        while(i--) if(living(inv[i])) pass += ({ inv[i] });
    }
    if(qtr) {
        inv = all_inventory(qtr);
        i   = sizeof(inv);
        while(i--) if(living(inv[i])) pass += ({ inv[i] });
    }
    if(cpit) {
        inv = all_inventory(cpit);
        i   = sizeof(inv);
        while(i--) if(living(inv[i])) pass += ({ inv[i] });
    }
    if(pside) {
        inv = all_inventory(pside);
        i   = sizeof(inv);
        while(i--) if(living(inv[i])) pass += ({ inv[i] });
    }
    if(cargo) {
        inv = all_inventory(cargo);
        i   = sizeof(inv);
        while(i--) if(living(inv[i])) pass += ({ inv[i] });
    }
    return pass;
}

string query_hud(object who) {
    object loc_ob;
    string loc_short, pilot_name;
    int crew;

    loc_ob    = find_object(current_room);
    loc_short = loc_ob ? (string)loc_ob->query_short() : "unknown";
    if(!loc_short || !strlen(loc_short)) loc_short = "unknown";
    pilot_name = (pilot && objectp(pilot)) ? (string)pilot->query_cap_name() : "none";
    crew       = sizeof(query_passengers());
    return sprintf(
        "\n=== EX-5 BEHEMOTH COCKPIT HUD ===\n"
        "Location: %-28s Heading: %s\n"
        "Hull MDC: %d/%d    Fuel: %d/%d    Speed: 1\n"
        "Pilot: %-20s Crew: %d\n"
        "=================================\n",
        loc_short, last_dir,
        hull_mdc, EX5_MAX_HULL_MDC, fuel, max_fuel,
        pilot_name, crew
    );
}

void power_on(object who) {
    object cpit;

    if(!who || !objectp(who)) return;
    if(is_powered) {
        if(who == pilot && !query_pilot_absent()) {
            write("The EX-5 is already powered.\n");
            return;
        }
        if(!query_pilot_absent()) {
            write("The EX-5 is already powered. " + (string)pilot->query_cap_name() +
                  " is at the controls.\n");
            return;
        }
        pilot    = who;
        piloting = 0;
        write("You take over the EX-5's controls.\n");
        tell_room(find_object(EX5_COCKPIT),
            (string)who->query_cap_name() + " takes over the EX-5's controls.\n",
            ({ who }));
        return;
    }
    is_powered = 1;
    pilot      = who;
    cpit       = find_object(EX5_COCKPIT);
    if(cpit)
        tell_room(cpit,
            "\n*** EX-5 BEHEMOTH POWER SYSTEMS ONLINE ***\n"
            "Reactor engaged.  All systems nominal.\n"
            "Hull MDC: "+hull_mdc+"/"+EX5_MAX_HULL_MDC+".  Fuel: "+fuel+"/"+max_fuel+".\n"
            "Pilot interface active.  Enter directions to move.\n\n",
            ({}));
}

void power_off(object who) {
    object cpit;

    if(!who || !objectp(who)) return;
    if(!is_powered) {
        write("The EX-5 is already offline.\n");
        return;
    }
    if(who != pilot && !query_pilot_absent()) {
        write("Only the pilot, " + (string)pilot->query_cap_name() +
              ", can power down the EX-5.\n");
        return;
    }
    is_powered = 0;
    pilot      = 0;
    piloting   = 0;
    cpit       = find_object(EX5_COCKPIT);
    if(cpit)
        tell_room(cpit,
            "\n*** EX-5 BEHEMOTH POWER SYSTEMS OFFLINE ***\n"
            "Reactor shutdown.  All displays dark.\n\n",
            ({}));
}

void pilot_move(object who, string dir) {
    object dest_ob, from_ob;
    object *passengers;
    string dest_path;
    int i;

    if(!is_powered) {
        if(who) write("The EX-5 is not powered.  Type 'power on' to start it.\n");
        return;
    }
    if(!check_pilot(who)) return;
    if(fuel < 1) {
        if(who) write("The EX-5 is out of fuel.  Return to the buried chamber to refuel.\n");
        return;
    }
    from_ob = find_object(current_room);
    if(!from_ob) {
        if(who) write("EX-5 location error.  Contact an admin.\n");
        return;
    }
    dest_path = (string)from_ob->query_exit(dir);
    if(!dest_path || !strlen(dest_path)) {
        if(who) write("The EX-5 cannot move that way. No exit in that direction.\n");
        return;
    }
    dest_ob = find_object(dest_path);
    if(!dest_ob) catch(dest_ob = load_object(dest_path));
    if(!dest_ob) {
        if(who) write("The EX-5 cannot move there.\n");
        return;
    }
    if(!(int)dest_ob->query_property("vehicle_accessible") &&
       !(int)dest_ob->query_property("ex5_accessible")) {
        if(who) write("The EX-5 cannot move into that area.\n");
        return;
    }
    tell_room(from_ob,
        "The EX-5 Behemoth turns and thunders away to the "+dir+".\n",
        ({}));
    last_dir     = dir;
    fuel--;
    set_location(dest_path);
    tell_room(dest_ob,
        "The ground shakes as an enormous humanoid machine stomps into the area from the "+
        dir+"!\n",
        ({}));
    passengers = query_passengers();
    i = sizeof(passengers);
    while(i--)
        if(passengers[i] && objectp(passengers[i]))
            catch(passengers[i]->describe_current_room(1));
}

void refuel(object who) {
    if(current_room != EX5_START) {
        if(who) write("The EX-5 must be in the buried chamber to refuel.\n");
        return;
    }
    fuel = max_fuel;
    if(who) write("The EX-5 fuel reserves restored to "+fuel+"/"+max_fuel+".\n");
}

void fire_weapon(object who, string target_name) {
    object loc_ob;
    object target;
    int dmg;
    int now;
    int remaining;
    string tname;

    if(!is_powered) {
        if(who) write("The EX-5 is not powered. Type 'power on' first.\n");
        return;
    }
    if(!check_pilot(who)) return;
    if(!target_name || !strlen(target_name)) {
        if(who) write("Fire at what? Syntax: fire <target>\n");
        return;
    }

    now       = time();
    remaining = WEAPON_COOLDOWN - (now - last_fire_time);
    if(last_fire_time > 0 && remaining > 0) {
        if(who)
            write("Particle beam capacitors still recharging. (" +
                  remaining + " second" + (remaining == 1 ? "" : "s") +
                  " remaining)\n");
        return;
    }

    loc_ob = find_object(current_room);
    if(!loc_ob) catch(loc_ob = load_object(current_room));
    if(!loc_ob) {
        if(who) write("EX-5 location error. Contact an admin.\n");
        return;
    }
    /* ex5-20261208 (owner 2026-12-08): no firing into "no attack" rooms. */
    if(loc_ob->query_property("no attack")) {
        if(who) write("Weapon systems locked: firing is not permitted in this area.\n");
        return;
    }

    tname  = lower_case(target_name);
    target = present(tname, loc_ob);
    if(!target) {
        if(who)
            write("No target matching '" + target_name +
                  "' in the EX-5's current zone.\n");
        return;
    }
    if(!living(target)) {
        if(who)
            write("The EX-5's targeting computer cannot lock a weapon solution\n"
                  "on that. Vehicle weapons require living targets.\n");
        return;
    }
    /* ex5-20261208 (owner 2026-12-08): vehicle weapons do not target players. */
    if(userp(target)) {
        if(who)
            write("The EX-5's targeting computer refuses: weapons will not lock on a player.\n");
        return;
    }

    dmg            = (random(6) + 1 + random(6) + 1) * 10;
    last_fire_time = now;

    tell_room(loc_ob,
        "A searing crack of energy erupts from the EX-5 Behemoth's particle arrays!\n",
        ({}));
    RIFTS_COMBAT_D->apply_vehicle_mdc_damage(target, dmg, PARTICLE_BEAM);
    if(who)
        write("Particle beam fires on " + (string)target->query_cap_name() +
              " for " + dmg + " MDC. Capacitors recharging " +
              WEAPON_COOLDOWN + " seconds.\n");
}
