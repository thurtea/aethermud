/* /domains/Praxis/equipment/ammo/eclip_base.c
   Shared base for energy clips (eclip-20261121). Charge is read and changed
   only through /daemon/eclip_d. The short shows the charge, and the charge
   is saved with the character (std/user/autosave.c object state), so a
   partly used clip stays partly used after a relog or a reboot. */

inherit "/std/Object";

#define ECLIP_D "/daemon/eclip_d"

string query_short() {
    string s;

    s = ::query_short();
    if(!s) return s;
    return s + " (" + (int)ECLIP_D->query_charge(this_object()) + "/" +
        (int)ECLIP_D->query_capacity(this_object()) + ")";
}

mapping query_save_state() { return (mapping)ECLIP_D->clip_state(this_object()); }

void restore_save_state(mixed st) { ECLIP_D->restore_clip_state(this_object(), st); }
