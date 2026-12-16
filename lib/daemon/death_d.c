/* /daemon/death_d.c */
/* AetherMUD - Rifts player death and recovery (death-20261122).
   Owner decisions 2026-11-22:
   - Every Rifts player death leaves a lootable corpse holding everything
     carried and worn (auto-load items stay, as before).
   - One life is deducted exactly once, saved before anything else moves.
   - Zero lives: no permanent death. The same recovery runs; the existing
     10 percent XP loss and 10 percent credit chip still apply there.
   - Recovery scene: STEPS lines, STEP_DELAY seconds apart, progress saved
     per step. Vampires get a separate torpor text, same mechanics.
   - Afterwards: one persistent scar (never the same text twice) and a
     return to the death room, or the respawn point if it will not load.
   Sunlight on return (decision C) is a later slice. */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

#define RECOVERY_ROOM "/domains/Praxis/death/recovery_room"
#define FALLBACK_ROOM "/domains/Praxis/rifts_welcome"
#define STEP_DELAY    4
#define STEPS         3

/* Player properties (saved with the character):
   rifts_recovery_step  1..STEPS while recovering, 0 otherwise
   rifts_recovery_room  file name of the room the character died in
   rifts_recovery_vamp  1 if the torpor text is used
   rifts_scars          string array of scar texts already given */

/* name -> the player OBJECT whose next step is scheduled. Keyed by name but
   holding the object: when that object is destructed (quit, link loss) its
   value becomes 0, so a fresh login of the same character is scheduled again.
   (v1 stored 1 here: a call_out lost with the old object left the name marked
   forever and the resumed scene never advanced; run suite-20261122-193818-993287.) */
static mapping pending;

int is_vampire(object who);
void schedule(object who);
void step(object who);
void finish(object who);
string pick_scar(object who);
void strip_to_corpse(object who, object room);
string return_room(object who);

void create() {
    ::create();
    pending = ([]);
}

int is_vampire(object who) {
    string race;

    race = (string)who->query_race();
    return race && strsrch(lower_case(race), "vampire") != -1;
}

string *human_lines() {
    return ({
        "Darkness. Somewhere far off, boots crunch on broken concrete.",
        "Two figures kneel beside you. One presses a field dressing to your\n"
        "wounds while the other checks for a pulse.",
        "\"Still breathing,\" one of them mutters. They patch what they can,\n"
        "haul you upright and point you back the way you came.",
    });
}

string *vampire_lines() {
    return ({
        "Your body locks rigid. The hunger drags you down into torpor.",
        "Time passes without meaning. Slowly, stolen blood stirs in your veins.",
        "Your eyes snap open. The wounds have closed, and the hunt calls you\n"
        "back to where you fell.",
    });
}

string *scar_list() {
    return ({
        "a jagged scar across the left cheek",
        "a puckered burn scar on the right forearm",
        "a pale line of stitches along the jaw",
        "a ragged scar through the left eyebrow",
        "a starburst scar below the collarbone",
        "a knotted scar across the knuckles",
        "a long surgical scar down the side of the neck",
        "a crescent of bite scars on the shoulder",
        "a shiny patch of grafted skin on the back of one hand",
        "a notch missing from the right ear",
        "a thin white scar across the bridge of the nose",
        "a cluster of shrapnel scars along the ribs",
        "a deep groove scarred into the scalp",
        "a twisted scar around the left wrist",
    });
}

/* Called from std/user.c die() for a Rifts player. died_here is the room
   the character died in. Returns 1 when the death was handled. */
int rifts_death(object who, object died_here) {
    int lives, tmp, credits, chip_amount;
    object chip;
    string room;

    if(!who || !userp(who)) return 0;
    if(previous_object() != who) return 0;

    /* Already recovering (a damage tick landed mid-scene): never deduct twice. */
    if((int)who->query_property("rifts_recovery_step") > 0) {
        if((int)who->query_stats("rifts_hp") < 1) who->set_stats("rifts_hp", 1);
        if((int)who->query_stats("MDC") < 0) who->set_stats("MDC", 0);
        who->cease_all_attacks();
        return 1;
    }

    lives = (int)who->query_property("rifts_lives");
    room = died_here ? file_name(died_here) : "";
    if(room == RECOVERY_ROOM) room = "";

    /* Per-viewer name (identity system, std/living.c tell_room_living). */
    who->tell_room_living(died_here ? died_here : environment(who), who, 0,
        " crumples and lies still.");

    /* 1. Deduct the life and record the recovery, saved together, first. */
    if(lives > 0) who->set_property("rifts_lives", lives - 1);
    who->set_property("rifts_recovery_step", 1);
    who->set_property("rifts_recovery_room", room);
    who->set_property("rifts_recovery_vamp", is_vampire(who) ? 1 : 0);
    who->save_player((string)who->query_name());

    /* 2. Zero lives: the existing XP and credit penalties (no permanent death). */
    if(lives < 1) {
        catch(who->rifts_death_pvp_check());
        if((int)who->query_level() > 1) {
            tmp = (int)who->query_exp() / 10;
            if(tmp > 0) who->add_exp(-tmp);
        }
        credits = (int)who->query_money("credits");
        chip_amount = credits / 10;
        if(chip_amount > 0 && died_here) {
            /* The old code dropped the chip without taking the credits,
               which created money; take them first. */
            who->add_money("credits", -chip_amount);
            chip = new("/obj/credit_chip");
            chip->set_credits(chip_amount);
            chip->move(died_here);
        }
    }

    /* 3. Corpse with everything carried and worn, at the death room. */
    who->cease_all_attacks();
    strip_to_corpse(who, died_here ? died_here : environment(who));

    /* 4. Into the recovery scene. */
    message("death", "Everything goes dark.\nLives remaining: " +
        (lives > 0 ? lives - 1 : 0) + ".", who);
    who->move(RECOVERY_ROOM);
    who->save_player((string)who->query_name());
    schedule(who);
    return 1;
}

void strip_to_corpse(object who, object room) {
    object corpse;
    object *stuff;
    int i;

    if(!room) return;
    corpse = new("/std/rifts_corpse");
    corpse->set_name((string)who->query_cap_name());
    corpse->move(room);
    catch(RIFTS_D->drop_death_blood(who, room));
    i = sizeof(stuff = all_inventory(who));
    while(i--) {
        if(!objectp(stuff[i])) continue;
        if((int)stuff[i]->is_germ()) { stuff[i]->remove(); continue; }
        if((mixed *)stuff[i]->query_auto_load()) continue;
        stuff[i]->move(corpse);
    }
}

void schedule(object who) {
    string name;

    if(!who) return;
    name = (string)who->query_name();
    if(pending[name] == who) return;          /* this object already has its step queued */
    pending[name] = who;
    call_out("step", STEP_DELAY, who);
}

/* Called by the recovery room's init(): login, reconnect, or a daemon
   reload all resume from the saved step. Never deducts anything. */
void resume(object who) {
    if(!who || !userp(who)) return;
    if((int)who->query_property("rifts_recovery_step") < 1) {
        /* Nothing to recover from (for example reconnecting after the scene
           ended while net-dead): leave the exitless room. */
        who->move_player(return_room(who));
        return;
    }
    schedule(who);
}

void step(object who) {
    int s;
    string *lines;

    if(!who) return;
    if(pending[(string)who->query_name()] == who) map_delete(pending, (string)who->query_name());
    /* Net-dead or not in the room: stop; resume() picks it up again. */
    if(!interactive(who) || !environment(who) ||
       file_name(environment(who)) != RECOVERY_ROOM) return;
    s = (int)who->query_property("rifts_recovery_step");
    if(s < 1) return;
    lines = (int)who->query_property("rifts_recovery_vamp") ? vampire_lines() : human_lines();
    if(s <= sizeof(lines)) message("my_action", lines[s - 1], who);
    if(s >= STEPS) { finish(who); return; }
    who->set_property("rifts_recovery_step", s + 1);
    who->save_player((string)who->query_name());
    schedule(who);
}

string pick_scar(object who) {
    string *have, *left;

    have = (string *)who->query_property("rifts_scars");
    if(!pointerp(have)) have = ({});
    left = scar_list() - have;
    if(!sizeof(left)) return 0;
    return left[random(sizeof(left))];
}

string return_room(object who) {
    string region;

    region = (string)who->query_property("respawn_room");
    if(!region || !sizeof(region)) region = (string)who->getenv("start_region");
    if(!region || !sizeof(region)) region = FALLBACK_ROOM;
    return region;
}

void finish(object who) {
    string room, scar, *have;
    object dest;
    int is_mdc, restore_val;

    is_mdc = (int)RIFTS_D->is_mdc_race((string)who->query_race());
    if(is_mdc) {
        restore_val = (int)who->query_stats("max_MDC") / 4;
        if(restore_val < 1) restore_val = 1;
        who->set_stats("MDC", restore_val);
    } else {
        restore_val = (int)who->query_stats("max_rifts_hp") / 4;
        if(restore_val < 1) restore_val = 1;
        who->set_stats("rifts_hp", restore_val);
    }

    scar = pick_scar(who);
    if(scar) {
        have = (string *)who->query_property("rifts_scars");
        if(!pointerp(have)) have = ({});
        who->set_property("rifts_scars", have + ({ scar }));
    }

    room = (string)who->query_property("rifts_recovery_room");
    dest = 0;
    if(room && sizeof(room)) {
        dest = find_object(room);
        if(!dest) catch(dest = load_object(room));
    }
    who->set_property("rifts_recovery_step", 0);
    who->set_property("rifts_recovery_room", "");
    who->set_property("rifts_recovery_vamp", 0);
    who->save_player((string)who->query_name());

    if(scar) message("my_action", "You will carry " + scar + " from this.", who);
    if(dest) {
        who->move_player(dest);
        message("my_action", "You are back where you fell. " + restore_val + " " +
            (is_mdc ? "MDC" : "HP") + " restored. Your gear is on your corpse here.", who);
    } else {
        who->move_player(return_room(who));
        message("my_action", "The place where you fell cannot be reached, so you were\n"
            "brought to safety instead. " + restore_val + " " + (is_mdc ? "MDC" : "HP") +
            " restored. Your gear is on your corpse where you fell.", who);
    }
    who->save_player((string)who->query_name());
}

/* Scar lines for look; called by std/user.c query_long(). */
string scar_look(object who) {
    string *have, out, subj;
    int i;

    have = (string *)who->query_property("rifts_scars");
    if(!pointerp(have) || !sizeof(have)) return "";
    subj = capitalize((string)who->query_subjective());
    out = "";
    for(i = 0; i < sizeof(have); i++) out += subj + " has " + have[i] + ".\n";
    return out;
}
