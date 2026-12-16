/* /d/Praxis/equipment/grenades/smoke_cloud.c */
/* grenades-20261208 (owner 2026-12-08, N2 Q7): the room object a smoke grenade leaves. While it is in a room,
   daemon/rifts_combat.c gives -5 to strike to anyone there wielding a ranged weapon (id rifts_smoke_cloud).
   It clears after 60 seconds (four melees); another smoke grenade in the same room restarts the time. Look and
   room display are unchanged apart from the cloud showing as an object. */

inherit "/std/Object";

#define SMOKE_SECONDS 60

void create() {
    ::create();
    set_name("smoke cloud");
    set_id( ({ "smoke cloud", "cloud", "rifts_smoke_cloud" }) );
    set_short("a thick cloud of grey smoke");
    set_long(
        "Dense grey smoke hangs in the air. Aiming a ranged weapon through\n"
        "it is hard. It will clear within a minute.");
    set_mass(0);
    set_value(0);
    set_prevent_get("The smoke slips through your fingers.");
    if(clonep()) call_out("clear_smoke", SMOKE_SECONDS);
}

void refresh_smoke() {
    remove_call_out("clear_smoke");
    call_out("clear_smoke", SMOKE_SECONDS);
}

void clear_smoke() {
    if(environment())
        message("environment", "The smoke clears.", environment());
    remove();
}
