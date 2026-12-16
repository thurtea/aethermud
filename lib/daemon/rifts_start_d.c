/* /daemon/rifts_start_d.c */
/* Central starting package daemon for Rifts characters. */
/* Called from setter.c finish_creation() after race/OCC/alignment selection. */

#include <daemons.h>

#define EQ_PATH "/domains/Praxis/equipment/"

/* ── Equipment helpers ────────────────────────────────────────────────────── */

/* Set only while assign_occ() runs (post-creation OCC from staff): credits
   are added to the existing balance instead of a second card, and
   everything given is recorded for the staff report.
   Creation and assignment alike: an item the character cannot carry is
   never lost or dropped. Its file is added to the saved env "kit_pending"
   and the item destroyed; 'collect' (/cmds/mortal/_collect) delivers it
   later, removing the entry only when the move succeeds.
   (release-20261121) */
static int __Assigning;
static string *__Given;
static int __Credits;
static int __NoKit;
static int __HthCalls;

string *query_pending_kit(object player);

private void add_pending(object player, string file) {
    string cur;

    cur = (string)player->getenv("kit_pending");
    player->setenv("kit_pending", (cur && sizeof(cur)) ? cur + ";" + file : file);
}

/* pets-20261122: a kit pet is a living object, and std/Object.c never moves
   a living object into a living one, so it can never be carried. Its kit
   entry is held like an over-weight item and delivered into the character's
   room instead, bound through the pet's own set_owner(). Only these files. */
#define KIT_PETS ({ EQ_PATH + "trained_hawk" })

int is_kit_pet(string file) {
    if(!file) return 0;
    if(strlen(file) > 2 && file[<2..] == ".c") file = file[0..<3];
    return member_array(file, KIT_PETS) != -1;
}

/* Places one kit pet beside the player and binds it. Returns 1 only when the
   pet is in the player's room, owned by the player and (with the pet bond in
   place) carries a bond id; otherwise nothing is left behind and 0 is
   returned, so the held entry stays. */
private int deliver_kit_pet(object player, string file) {
    object env, ob;

    if(!player || !interactive(player) || !is_kit_pet(file)) return 0;
    env = environment(player);
    if(!env || living(env)) return 0;
    ob = 0;
    catch(ob = clone_object(file));
    if(!ob) return 0;
    if((int)ob->move(env) != 0 || environment(ob) != env) {
        ob->remove(); if(ob) destruct(ob); return 0;
    }
    catch(ob->set_owner(player));
    if((object)ob->query_owner() != player ||
       (function_exists("query_bond_id", ob) && !(string)ob->query_bond_id())) {
        ob->remove(); if(ob) destruct(ob); return 0;
    }
    tell_object(player, "A trained hawk glides down and settles beside you. "
        "It is bound to you now.\n");
    return 1;
}

/* Removes one held entry for file (the first match only). */
private void drop_pending(object player, string file) {
    string *items;
    int i;

    items = query_pending_kit(player);
    for(i = 0; i < sizeof(items); i++)
        if(items[i] == file) { items = items[0..i-1] + items[i+1..]; break; }
    if(sizeof(items)) player->setenv("kit_pending", implode(items, ";"));
    else player->remove_env("kit_pending");
}

/* Delivers every held kit pet the player's room can take now. The entry is
   removed in the same execution as a confirmed delivery, so a later kit
   call, login or 'collect' finds nothing left to deliver. */
private string *deliver_held_pets(object player) {
    string *items, *got;
    int i;

    got = ({});
    if(!player) return got;
    items = query_pending_kit(player);
    for(i = 0; i < sizeof(items); i++) {
        if(!is_kit_pet(items[i])) continue;
        if(!deliver_kit_pet(player, items[i])) continue;
        drop_pending(player, items[i]);
        got += ({ "a trained hawk (in the room with you)" });
        catch(log_file("kit_pending", sprintf("%s %s kit pet %s delivered to %s\n",
            ctime(time()), (string)player->query_name(), items[i],
            file_name(environment(player)))));
    }
    if(sizeof(got)) catch(player->save_player((string)player->query_name()));
    return got;
}

/* call_out target after a kit is granted: by then chargen has moved the new
   character to the start room. Anything not delivered stays held. */
static void deferred_pet_delivery(object player) {
    if(!player) return;
    if(!sizeof(deliver_held_pets(player)) &&
       sizeof(filter_array(query_pending_kit(player), (: is_kit_pet :))))
        tell_object(player, "Your trained hawk is held for you: type 'collect' "
            "in an ordinary room to call it.\n");
}

private void place_item(object player, object ob) {
    string sh;

    if(!ob) return;
    sh = (string)ob->query_short();
    if(is_kit_pet(base_name(ob))) {
        add_pending(player, base_name(ob));
        if(__Assigning) __Given += ({ sh + " (joins you in your room)" });
        ob->remove();
        if(ob) destruct(ob);
        call_out("deferred_pet_delivery", 3, player);
        return;
    }
    if((int)ob->move(player) == 0) {
        if(__Assigning) __Given += ({ sh });
        return;
    }
    add_pending(player, base_name(ob));
    if(__Assigning) __Given += ({ sh + " (held: too heavy to carry now)" });
    tell_object(player, "You cannot carry " + sh + " yet. It is held for you: "
        "type 'collect' when you can carry it.\n");
    ob->remove();
    if(ob) destruct(ob);
}

/* Starting/OCC items held for this character (file names). */
string *query_pending_kit(object player) {
    string cur;

    if(!player) return ({});
    cur = (string)player->getenv("kit_pending");
    return (cur && sizeof(cur)) ? explode(cur, ";") : ({});
}

/* Delivers every held item that fits now. Only /cmds/mortal/_collect,
   for the player typing it. Returns ({ delivered shorts, still-held shorts }). */
mixed *collect_pending_kit(object player) {
    string *left, *got, *held, *items;
    object ob;
    int i;

    if(!player || player != this_player() || !previous_object() ||
       base_name(previous_object()) != "/cmds/mortal/_collect")
        return ({ ({}), ({}) });
    /* Kit pets first: placed in the room and bound, never moved into the
       inventory (pets-20261122). An undelivered one stays held. */
    got = deliver_held_pets(player);
    items = query_pending_kit(player);
    left = ({}); held = ({});
    for(i = 0; i < sizeof(items); i++) {
        if(is_kit_pet(items[i])) {
            left += ({ items[i] });
            held += ({ "a trained hawk (it can only join you in an ordinary room)" });
            continue;
        }
        ob = 0;
        catch(ob = clone_object(items[i]));
        if(!ob) { left += ({ items[i] }); held += ({ items[i] + " (cannot be made)" }); continue; }
        if((int)ob->move(player) == 0) {
            got += ({ (string)ob->query_short() });
        } else {
            left += ({ items[i] });
            held += ({ (string)ob->query_short() });
            ob->remove();
            if(ob) destruct(ob);
        }
    }
    if(sizeof(left)) player->setenv("kit_pending", implode(left, ";"));
    else player->remove_env("kit_pending");
    if(sizeof(got)) {
        catch(player->save_player((string)player->query_name()));
        catch(log_file("kit_pending", sprintf("%s %s collected %s; still held %d\n",
            ctime(time()), (string)player->query_name(), implode(got, ", "),
            sizeof(left))));
    }
    return ({ got, held });
}

private void give_item(object player, string file) {
    place_item(player, clone_object(EQ_PATH + file));
}

private void give_item_path(object player, string full_path) {
    place_item(player, clone_object(full_path));
}

/* callfix-20261129: static, not private: the driver never runs a call_out to a private function. */
static void deferred_wear_armor(object player, string keyword) {
    object *inv;
    object suit;
    string s;
    int i;

    if(!player || !objectp(player) || !keyword) return;
    inv = all_inventory(player);
    suit = 0;
    for(i = 0; i < sizeof(inv); i++) {
        if(!inv[i]) continue;
        if((int)inv[i]->is_armour() && inv[i]->id(keyword)) { suit = inv[i]; break; }
    }
    if(!suit || suit->query_worn()) return;
    /* callfix-20261129 (owner decision 2026-11-29): never take off what the pilot
       wears. With body armor on, the power armor stays carried and the pilot is told. */
    for(i = 0; i < sizeof(inv); i++) {
        if(!inv[i] || inv[i] == suit || !(int)inv[i]->is_armour()) continue;
        if(inv[i]->query_worn() == player &&
           (string)inv[i]->query_type() == "body armour") {
            s = (string)suit->query_short();
            if(!s) s = keyword;
            if(sizeof(s) > 2 && s[0..1] == "a ") s = s[2..];
            else if(sizeof(s) > 3 && s[0..2] == "an ") s = s[3..];
            tell_object(player, "Remove your body armor to climb into the " + s + ".\n");
            return;
        }
    }
    /* callfix-20261129 (owner decision B): wear it as the pilot. The armor's own
       wear() equips this_player(), which in a call_out is whoever started it (the
       staff member running setocc), so go through the pilot's own command, as
       deferred_equip_start() does. */
    catch(player->force_me("wear " + keyword));
}

/* Wear starting armour and wield a starting weapon so new characters
   enter the world equipped (added 2026-11-13).  Power armour is handled
   separately by auto_wear_power_armor(). */
static void deferred_equip_start(object player) {
    object *inv;
    string *ids;
    int i, wielded;

    if(!player || !objectp(player)) return;
    inv = all_inventory(player);
    wielded = 0;
    for(i = 0; i < sizeof(inv); i++) {
        if(!inv[i]) continue;
        ids = (string *)inv[i]->query_id();
        if(!ids || !sizeof(ids)) continue;
        if((int)inv[i]->is_armour()) {
            if(inv[i]->query_worn()) continue;
            if((int)inv[i]->query_property("power_armor")) continue;
            if((int)player->query_property("dragon_sized") &&
               !(int)inv[i]->query_property("dragon_sized")) continue;
            catch(player->force_me("wear " + ids[0]));
        } else if(!wielded && (int)inv[i]->is_weapon()) {
            if(!inv[i]->query_wielded())
                catch(player->force_me("wield " + ids[0]));
            wielded = 1;
        }
    }
}

private void auto_wear_power_armor(object player, string occ) {
    string s;

    s = lower_case(occ);
    if(s == "glitter boy pilot")
        call_out("deferred_wear_armor", 1, player, "glitter boy");
    else if(s == "cs samas rpa pilot")
        call_out("deferred_wear_armor", 1, player, "samas");
}

private void give_credits(object player, int amount) {
    object card;
    if(__Assigning) {
        /* A new credcard only transfers its value at a zero balance. */
        if(amount > 0) player->add_money("credits", amount);
        __Credits += amount;
        return;
    }
    card = clone_object("/obj/credcard");
    if(card) {
        card->init_arg(sprintf("%d", amount));
        card->move(player);
    }
}

private void give_equip(object player, string occ) {
    string s;
    s = lower_case(occ);

    switch(s) {

    /* ── CS / Coalition ──────────────────────────────────────────────────────── */
    case "cs grunt":
    case "cs dead boy":
    case "coalition soldier":
        give_item(player, "dead_boy_armor.c");
        give_item(player, "cp30_laser.c");
        give_item(player, "e_clip.c");
        give_item(player, "e_clip.c");
        give_item(player, "military_radio.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    case "cs ranger":
    case "cs military specialist":
        give_item(player, "coalition_grunt_armor.c");
        give_item(player, "cp40_laser.c");
        give_item(player, "personal_radio.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Headhunter ──────────────────────────────────────────────────────────── */
    case "headhunter":
        give_item(player, "c18_pistol.c");
        give_item(player, "vibro_knife.c");
        give_item(player, "environmental_body_armor.c");
        give_item(player, "handcuffs.c");
        give_credits(player, (random(6)+1 + random(6)+1 + random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Bounty Hunter ──────────────────────────────────────────────────────── */
    case "bounty hunter":
        give_item(player, "c18_pistol.c");
        give_item(player, "vibro_knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "handcuffs.c");
        give_item(player, "personal_radio.c");
        give_credits(player, (random(6)+1 + random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Mercenary / Merc Soldier ────────────────────────────────────────────── */
    case "mercenary":
    case "merc soldier":
        give_item(player, "c18_pistol.c");
        give_item(player, "vibro_knife.c");
        give_item(player, "environmental_body_armor.c");
        give_item(player, "e_clip.c");
        give_item(player, "e_clip.c");
        give_credits(player, (random(6)+1 + random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Special Forces ──────────────────────────────────────────────────────── */
    case "special forces (merc)":
        give_item(player, "environmental_body_armor.c");
        give_item(player, "cp40_laser.c");
        give_item(player, "vibro_knife.c");
        give_item(player, "personal_radio.c");
        give_credits(player, (random(6)+1 + random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Assassin ───────────────────────────────────────────────────────────── */
    case "assassin":
    case "master assassin":
        give_item(player, "vibro_knife.c");
        give_item(player, "vibro_knife.c");
        give_item(player, "leather_jacket.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Wilderness Scout ───────────────────────────────────────────────────── */
    case "wilderness scout":
    case "kankoran":
        give_item(player, "leather_jacket.c");
        give_item(player, "vibro_knife.c");
        give_item(player, "personal_radio.c");
        give_item(player, "rations.c");
        give_item(player, "rations.c");
        give_item(player, "rope.c");
        give_item(player, "trained_hawk.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Tribal Warrior ──────────────────────────────────────────────────────── */
    case "tribal warrior":
        give_item(player, "obsidian_blade.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "trained_hawk.c");
        give_item(player, "rations.c");
        give_credits(player, (random(6)+1) * 100);
        break;

    /* ── Cyber-Knight ───────────────────────────────────────────────────────── */
    case "cyber-knight":
    case "knight (europe)":
    case "royal knight":
        give_item(player, "short_sword.c");
        give_item_path(player, "/domains/newcamelot/equipment/knight_shield.c");
        give_item(player, "chain_mail.c");
        give_item(player, "knife.c");
        give_item(player, "backpack.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Juicer variants ────────────────────────────────────────────────────── */
    case "juicer":
    case "ninja juicer":
    case "delphi juicer":
    case "hyperion juicer":
        give_item(player, "environmental_body_armor.c");
        give_item(player, "vibro_sword.c");
        give_credits(player, (random(6)+1) * 100);
        break;

    /* ── Vagabond ───────────────────────────────────────────────────────────── */
    case "vagabond":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "rations.c");
        give_item(player, "rations.c");
        give_item(player, "rope.c");
        give_credits(player, (random(4)+1) * 100);
        break;

    /* ── City Rat ───────────────────────────────────────────────────────────── */
    case "city rat":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "personal_radio.c");
        give_credits(player, (random(6)+1) * 100);
        break;

    /* ── Rogue Scholar ───────────────────────────────────────────────────────── */
    case "rogue scholar":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "personal_radio.c");
        give_item(player, "field_journal.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Rogue Scientist ─────────────────────────────────────────────────────── */
    case "rogue scientist":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "science_kit.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Operator ───────────────────────────────────────────────────────────── */
    case "operator":
    case "cs technical officer":
        give_item(player, "c18_pistol.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "rations.c");
        give_item(player, "rations.c");
        give_item(player, "tool_kit.c");
        give_credits(player, (random(6)+1 + random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Techno-Wizard ───────────────────────────────────────────────────────── */
    case "techno-wizard":
        give_item(player, "c18_pistol.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "knife.c");
        give_item(player, "spell_components.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Ley Line Walker / Ley Line Rifter / Shaman ─────────────────────────── */
    case "ley line walker":
    case "ley line rifter":
    case "shaman":
    case "air warlock":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_credits(player, (random(6)+1) * 100);
        break;

    /* ── Mystic ──────────────────────────────────────────────────────────────── */
    case "mystic":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_credits(player, (random(6)+1) * 100);
        break;

    /* ── Shifter ─────────────────────────────────────────────────────────────── */
    case "shifter":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "ritual_components.c");
        give_credits(player, (random(6)+1) * 100);
        break;

    /* ── Body Fixer ──────────────────────────────────────────────────────────── */
    case "body fixer":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "first_aid_kit.c");
        give_item(player, "medical_bag.c");
        give_credits(player, (random(6)+1 + random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Cyber-Doc ───────────────────────────────────────────────────────────── */
    case "cyber-doc":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "first_aid_kit.c");
        give_item(player, "medical_bag.c");
        give_credits(player, (random(6)+1 + random(6)+1 + random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Gunfighter ─────────────────────────────────────────────────────────── */
    case "gunfighter":
        give_item(player, "c18_pistol.c");
        give_item(player, "c18_pistol.c");
        give_item(player, "vibro_knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "personal_radio.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Palmer ─────────────────────────────────────────────────────────────── */
    case "palmer":
        give_item(player, "c18_pistol.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "id_card.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    case "palmer2":
        give_item(player, "c18_pistol.c");
        give_item(player, "c18_pistol.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "field_journal.c");
        give_item(player, "id_card.c");
        give_credits(player, (random(6)+1 + random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Necromancer ────────────────────────────────────────────────────────── */
    case "necromancer":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "bone_dust.c");
        give_credits(player, (random(4)+1) * 100);
        break;

    /* ── Borg ───────────────────────────────────────────────────────────────── */
    case "borg":
        player->set_property("built_in_mdc", 80);
        catch(BIONIC_D->install_bionic(player, "all", "full_borg_conversion"));
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── NGR ─────────────────────────────────────────────────────────────────── */
    case "ngr soldier":
        give_item(player, "ngr_body_armor.c");
        give_item(player, "ngr_rail_gun.c");
        give_item(player, "personal_radio.c");
        give_item(player, "vibro_knife.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    case "ngr mechanic":
        give_item(player, "ngr_body_armor.c");
        give_item(player, "c18_pistol.c");
        give_item(player, "tool_kit.c");
        give_item(player, "computer_pad.c");
        give_item(player, "personal_radio.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Atlantean Tattoo Warrior ────────────────────────────────────────────── */
    case "tattoo warrior":
    case "tattooed man":
    case "atlantean nomad":
        give_item(player, "vibro_sword.c");
        give_item(player, "environmental_body_armor.c");
        give_item(player, "e_clip.c");
        give_item(player, "e_clip.c");
        give_credits(player, (random(4)+1 + random(4)+1) * 100);
        break;

    /* ── Kittani ─────────────────────────────────────────────────────────────── */
    case "kittani warrior":
        give_item_path(player,
            "/domains/Praxis/equipment/power_armor/kittani_power_armor.c");
        give_item(player, "kittani_laser.c");
        give_item(player, "vibro_knife.c");
        give_credits(player, (random(4)+1) * 1000);
        break;

    case "kittani field mechanic":
        give_item(player, "kittani_laser.c");
        give_item(player, "tool_kit.c");
        give_item(player, "computer_pad.c");
        give_item(player, "leather_jacket.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Glitter Boy Pilot ──────────────────────────────────────────────────── */
    case "glitter boy pilot":
        give_item_path(player,
            "/domains/Praxis/equipment/power_armor/GB_Glitter_Boy.c");
        give_item(player, "c18_pistol.c");
        give_item(player, "vibro_knife.c");
        give_item(player, "personal_radio.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── CS SAMAS RPA Pilot ─────────────────────────────────────────────────── */
    case "cs samas rpa pilot":
        give_item_path(player,
            "/domains/Praxis/equipment/power_armor/PA-06A_SAMAS.c");
        give_item(player, "cp30_laser.c");
        give_item(player, "e_clip.c");
        give_item(player, "military_radio.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    case "maxi-man":
    case "crazy":
        give_item(player, "environmental_body_armor.c");
        give_item(player, "vibro_knife.c");
        give_item(player, "cp30_laser.c");
        give_item(player, "e_clip.c");
        give_credits(player, (random(6)+1 + random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Forger ──────────────────────────────────────────────────────────────── */
    case "forger":
        give_item(player, "c18_pistol.c");
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "field_journal.c");
        give_item(player, "personal_radio.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Freelance Spy ───────────────────────────────────────────────────────── */
    case "freelance spy":
        give_item(player, "c18_pistol.c");
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "personal_radio.c");
        give_item(player, "handcuffs.c");
        give_credits(player, (random(6)+1 + random(6)+1 + random(6)+1) * 100);
        break;

    /* ── ISS Peacekeeper ─────────────────────────────────────────────────────── */
    case "iss peacekeeper":
    case "ntset protector":
        give_item(player, "coalition_grunt_armor.c");
        give_item(player, "cp30_laser.c");
        give_item(player, "e_clip.c");
        give_item(player, "handcuffs.c");
        give_item(player, "personal_radio.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── ISS Specter ─────────────────────────────────────────────────────────── */
    case "iss specter":
        give_item(player, "c18_pistol.c");
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "personal_radio.c");
        give_item(player, "handcuffs.c");
        give_credits(player, (random(6)+1 + random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Pirate (S.A.) ───────────────────────────────────────────────────────── */
    case "pirate (s.a.)":
    case "pirate":
        give_item(player, "vibro_sword.c");
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "rope.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Sailor (S.A.) ───────────────────────────────────────────────────────── */
    case "sailor (s.a.)":
    case "sailor":
        give_item(player, "leather_jacket.c");
        give_item(player, "knife.c");
        give_item(player, "rope.c");
        give_item(player, "personal_radio.c");
        give_item(player, "rations.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Professional Thief ──────────────────────────────────────────────────── */
    case "professional thief":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "handcuffs.c");
        give_item(player, "rope.c");
        give_item(player, "c18_pistol.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    case "smuggler":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "handcuffs.c");
        give_item(player, "rope.c");
        give_item(player, "c18_pistol.c");
        give_item(player, "personal_radio.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        player->add_money("black credits", (random(6)+1) * 100);
        break;

    /* ── Gifted Gypsy ───────────────────────────────────────────────────────── */
    case "gifted gypsy":
        give_item(player, "knife.c");
        give_item(player, "leather_jacket.c");
        give_item(player, "personal_radio.c");
        give_item(player, "spell_components.c");
        give_credits(player, (random(6)+1) * 100);
        break;

    /* ── Psychic / pilot extras ─────────────────────────────────────────────── */
    case "mind melter":
        give_item(player, "leather_jacket.c");
        give_credits(player, (random(6)+1) * 100);
        break;

    case "nega-psychic":
        give_item(player, "c18_pistol.c");
        give_item(player, "leather_jacket.c");
        give_credits(player, (random(6)+1) * 100);
        break;

    case "atlantean slave":
        give_item(player, "knife.c");
        give_item(player, "vibro_knife.c");
        give_item(player, "leather_jacket.c");
        give_credits(player, (random(4)+1) * 100);
        break;

    case "robot pilot":
        give_item_path(player,
            "/domains/Praxis/equipment/power_armor/NG_EX10_Samson.c");
        give_item(player, "c18_pistol.c");
        give_item(player, "personal_radio.c");
        give_credits(player, (random(6)+1 + random(6)+1) * 100);
        break;

    /* ── Default ─────────────────────────────────────────────────────────────── */
    case "none":
    default:
        /* The no-OCC kit. A post-creation OCC with no kit of its own gets
           nothing here: the character already received this at creation. */
        if(__Assigning) {
            __NoKit = 1;
            break;
        }
        give_item(player, "leather_jacket.c");
        give_item(player, "knife.c");
        /* grenades-20261208 (owner 2026-12-08, Part A option a): a free vibro-knife, so a new character can
           hurt an M.D.C. foe before buying anything (cheapest M.D. weapon in a shop is 2,000 credits). */
        give_item(player, "vibro_knife.c");
        give_credits(player, 500);
        break;
    }
}

/* ── H2H bonus helper ────────────────────────────────────────────────────── */
/* Applies melee and attack bonuses for a given Hand-to-Hand type string. */

private int *hth_values(string hth_type) {
    string s;
    int m;
    int a;

    s = lower_case(hth_type);
    m = 2; a = 2;
    if(strsrch(s, "dragon") != -1)              { m = 9; a = 9; }
    else if(strsrch(s, "vampire") != -1)         { m = 8; a = 8; }
    else if(strsrch(s, "martial arts") != -1)    { m = 7; a = 7; }
    else if(strsrch(s, "cyber-knight") != -1)    { m = 6; a = 6; }
    else if(strsrch(s, "commando") != -1)        { m = 6; a = 6; }
    else if(strsrch(s, "combat 4") != -1)        { m = 5; a = 5; }
    else if(strsrch(s, "expert") != -1)          { m = 5; a = 5; }
    else if(strsrch(s, "combat 3") != -1)        { m = 4; a = 4; }
    return ({ m, a });
}

/* Public: the melee/attack bonus of a hand-to-hand style name, as do_hth
   grants it. Used by std/user.c to rebuild a saved style at login. */
int *query_hth_values(string hth_type) {
    if(!hth_type || !sizeof(hth_type)) return ({ 0, 0 });
    return hth_values(hth_type);
}

/* Hand-to-hand is SET, not added: set_hth_bonus() (std/living/skills.c)
   replaces the character's previous H2H bonus, so a repeat cannot stack.
   The style and its numbers are saved (rifts_hth, rifts_hth_bonus) and
   rebuilt at login, because skill bonuses themselves are not saved. */
private void do_hth(object player, string hth_type) {
    int *v;

    v = hth_values(hth_type);
    __HthCalls++;
    player->setenv("rifts_hth", capitalize(hth_type));
    player->setenv("rifts_hth_bonus", sprintf("%d,%d", v[0], v[1]));
    player->set_hth_bonus(v[0], v[1]);
}

/* OCC package skill grant. Creation: unchanged (grant_skill, which never
   overwrites). Post-creation assignment also raises an existing LOWER
   skill to the OCC's stated start, never lowering one. */
private void occ_skill(object player, string skill, int start) {
    int cur;

    cur = (int)RIFTS_SKILLS_D->query_skill_pct(player, skill);
    if(cur <= 0) {
        RIFTS_SKILLS_D->grant_skill(player, skill, start);
        return;
    }
    if(__Assigning && start > cur)
        RIFTS_SKILLS_D->set_skill_pct(player, skill, start);
}

/* ── Base skills ───────────────────────────────────────────────────────────── */
/* Granted to every character regardless of race or OCC. */
/* Native language is handled by LANGUAGE_D in finish_creation; skip here. */

private void do_base_skills(object player) {
    RIFTS_SKILLS_D->grant_skill(player, "literacy",        60);
    RIFTS_SKILLS_D->grant_skill(player, "mathematics basic", 45);
    RIFTS_SKILLS_D->grant_skill(player, "pilot automobile", 36);
}

/* ── OCC skill packages ────────────────────────────────────────────────────── */

private void do_occ_skills(object player, string occ, string race) {
    string s;

    s = lower_case(occ);

    switch(s) {

    case "headhunter":
    case "bounty hunter":
    case "mercenary":
        occ_skill(player, "wp energy rifle",      65);
        occ_skill(player, "wp energy pistol",     60);
        occ_skill(player, "military etiquette",   50);
        occ_skill(player, "detect ambush",        45);
        occ_skill(player, "tracking",             40);
        occ_skill(player, "wilderness survival",  40);
        occ_skill(player, "first aid",            50);
        do_hth(player, "combat 3");
        break;

    case "gunfighter":
        occ_skill(player, "wp energy pistol",     75);
        occ_skill(player, "wp revolver",            70);
        occ_skill(player, "detect ambush",        50);
        occ_skill(player, "land navigation",      45);
        occ_skill(player, "prowl",                40);
        occ_skill(player, "first aid",            45);
        do_hth(player, "expert");
        break;

    case "palmer":
        occ_skill(player, "lore psychic",         55);
        occ_skill(player, "research",             50);
        occ_skill(player, "tracking",             45);
        occ_skill(player, "streetwise",           45);
        occ_skill(player, "detect concealment",   50);
        occ_skill(player, "wp energy pistol",     50);
        do_hth(player, "basic");
        break;

    case "palmer2":
        occ_skill(player, "lore psychic",         65);
        occ_skill(player, "research",             60);
        occ_skill(player, "tracking",             55);
        occ_skill(player, "streetwise",           50);
        occ_skill(player, "detect concealment",   60);
        occ_skill(player, "intelligence",         55);
        occ_skill(player, "interrogation",        50);
        occ_skill(player, "wp energy pistol",     60);
        do_hth(player, "combat 3");
        break;

    case "coalition soldier":
        occ_skill(player, "wp energy rifle",      70);
        occ_skill(player, "wp energy pistol",     60);
        occ_skill(player, "military etiquette",   60);
        occ_skill(player, "detect ambush",        50);
        occ_skill(player, "radio basic",          60);
        occ_skill(player, "first aid",            55);
        do_hth(player, "expert");
        break;

    case "wilderness scout":
        occ_skill(player, "wilderness survival",  65);
        occ_skill(player, "track animals",        55);
        occ_skill(player, "hunting",              50);
        occ_skill(player, "identify plants",      45);
        occ_skill(player, "swimming",             50);
        occ_skill(player, "climbing",             55);
        occ_skill(player, "navigation",           40);
        occ_skill(player, "wp rifle",             60);
        occ_skill(player, "falconry",             40);
        do_hth(player, "combat 4");
        break;

    case "tribal warrior":
        occ_skill(player, "wilderness survival",  60);
        occ_skill(player, "track animals",        50);
        occ_skill(player, "hunting",              50);
        occ_skill(player, "land navigation",      40);
        occ_skill(player, "climbing",             50);
        occ_skill(player, "swimming",             45);
        occ_skill(player, "falconry",             35);
        occ_skill(player, "wp two ancient",       55);
        occ_skill(player, "wp rifle",             50);
        do_hth(player, "basic");
        break;

    case "vagabond":
        occ_skill(player, "streetwise",           36);
        occ_skill(player, "prowl",                30);
        occ_skill(player, "beg",                  40);
        occ_skill(player, "disguise",             30);
        occ_skill(player, "wp energy pistol",     50);
        do_hth(player, "basic");
        break;

    case "city rat":
        occ_skill(player, "streetwise",           46);
        occ_skill(player, "pick locks",           30);
        occ_skill(player, "pick pockets",         25);
        occ_skill(player, "prowl",                35);
        occ_skill(player, "concealment",          20);
        do_hth(player, "basic");
        break;

    case "ley line walker":
    case "ley line rifter":
        occ_skill(player, "lore magic",           60);
        occ_skill(player, "spell knowledge",      70);
        do_hth(player, "basic");
        break;

    case "mystic":
        occ_skill(player, "lore magic",           50);
        occ_skill(player, "meditation",           60);
        do_hth(player, "basic");
        break;

    case "mind melter":
        occ_skill(player, "detect psionics", 55);
        occ_skill(player, "meditation",      60);
        do_hth(player, "basic");
        break;

    case "cs grunt":
    case "cs dead boy":
        occ_skill(player, "wp energy rifle",      70);
        occ_skill(player, "military etiquette",   55);
        occ_skill(player, "pilot hovercraft",     52);
        occ_skill(player, "radio basic",          55);
        do_hth(player, "combat 3");
        break;

    case "juicer":
    case "ninja juicer":
    case "delphi juicer":
    case "hyperion juicer":
        occ_skill(player, "wp energy rifle",      65);
        occ_skill(player, "athletics", 0);   /* athletics-20261201 (C5): a bonus skill, held without a percentage */
        occ_skill(player, "acrobatics",           50);
        do_hth(player, "martial arts");
        break;

    case "cyber-knight":
        occ_skill(player, "wp sword",             65);
        occ_skill(player, "wp vibroblade",        55);
        occ_skill(player, "horsemanship",         55);
        do_hth(player, "cyber-knight");
        break;

    case "crazy":
        occ_skill(player, "wp energy rifle",      60);
        occ_skill(player, "wp energy pistol",     60);
        occ_skill(player, "athletics", 0);   /* athletics-20261201 (C5): a bonus skill, held without a percentage */
        occ_skill(player, "acrobatics",           55);
        do_hth(player, "martial arts");
        break;

    case "operator":
        occ_skill(player, "mechanical engineer",  50);
        occ_skill(player, "electrical engineer",  45);
        occ_skill(player, "pilot hover vehicle",  52);
        occ_skill(player, "salvage",              45);
        do_hth(player, "basic");
        break;

    case "techno-wizard":
        occ_skill(player, "magical engineering",  50);
        occ_skill(player, "lore magic",           55);
        occ_skill(player, "weapon systems",       50);
        do_hth(player, "basic");
        break;

    case "body fixer":
        occ_skill(player, "medical doctor",       60);
        occ_skill(player, "first aid",            75);
        occ_skill(player, "pathology",            50);
        do_hth(player, "basic");
        break;

    case "shifter":
    case "shaman":
        occ_skill(player, "dimensional travel",   50);
        occ_skill(player, "lore: demons & monsters", 55);
        occ_skill(player, "lore magic",           55);
        do_hth(player, "basic");
        break;

    case "necromancer":
        occ_skill(player, "lore: demons & monsters", 60);
        occ_skill(player, "lore magic",              55);
        occ_skill(player, "pathology",               50);
        do_hth(player, "basic");
        break;

    case "ngr soldier":
        occ_skill(player, "wp energy rifle",      65);
        occ_skill(player, "wp energy pistol",     60);
        occ_skill(player, "military etiquette",   60);
        occ_skill(player, "tactics",              45);
        occ_skill(player, "radio basic",          55);
        occ_skill(player, "first aid",            50);
        occ_skill(player, "land navigation",      40);
        do_hth(player, "expert");
        break;

    case "ngr mechanic":
        occ_skill(player, "mechanical engineer",  50);
        occ_skill(player, "robot mechanics",      45);
        occ_skill(player, "basic electronics",    50);
        occ_skill(player, "computer operation",   50);
        occ_skill(player, "radio basic",          45);
        occ_skill(player, "salvage",              40);
        do_hth(player, "basic");
        break;

    case "tattoo warrior":
        occ_skill(player, "wp sword",             65);
        occ_skill(player, "wp knife",             60);
        occ_skill(player, "lore magic",           55);
        occ_skill(player, "acrobatics",           50);
        occ_skill(player, "climbing",             50);
        occ_skill(player, "wilderness survival",  45);
        do_hth(player, "martial arts");
        break;

    case "kittani warrior":
        occ_skill(player, "wp energy rifle",      65);
        occ_skill(player, "wp energy pistol",     60);
        occ_skill(player, "wp sword",             60);
        occ_skill(player, "pilot power armor",    60);
        occ_skill(player, "military etiquette",   55);
        occ_skill(player, "tactics",              50);
        do_hth(player, "martial arts");
        break;

    case "kittani field mechanic":
        occ_skill(player, "mechanical engineer",  50);
        occ_skill(player, "advanced electronics", 45);
        occ_skill(player, "robot mechanics",      50);
        occ_skill(player, "weapon systems",       45);
        occ_skill(player, "computer operation",   55);
        do_hth(player, "basic");
        break;

    case "glitter boy pilot":
        occ_skill(player, "pilot power armor",  72);
        occ_skill(player, "weapon systems",     60);
        occ_skill(player, "wp energy rifle",    65);
        occ_skill(player, "radio basic",        55);
        occ_skill(player, "military etiquette", 45);
        occ_skill(player, "first aid",          45);
        do_hth(player, "expert");
        break;

    case "cs samas rpa pilot":
        occ_skill(player, "pilot power armor",  70);
        occ_skill(player, "weapon systems",     60);
        occ_skill(player, "wp energy rifle",    65);
        occ_skill(player, "radio basic",        60);
        occ_skill(player, "military etiquette", 55);
        occ_skill(player, "detect ambush",      40);
        do_hth(player, "expert");
        break;

    case "maxi-man":
        occ_skill(player, "boxing",         70);
        occ_skill(player, "body building",  70);
        occ_skill(player, "acrobatics",     65);
        occ_skill(player, "athletics", 0);   /* athletics-20261201 (C5): a bonus skill, held without a percentage */
        occ_skill(player, "gymnastics",     60);
        occ_skill(player, "climbing",       55);
        occ_skill(player, "running",        50);
        occ_skill(player, "swimming",       60);
        occ_skill(player, "wp energy rifle", 60);
        occ_skill(player, "wp knife",       60);
        do_hth(player, "commando");
        break;

    case "none":
        /* RCC-only: check race for species-appropriate combat style */
        s = lower_case(race);
        if(strsrch(s, "dragon") != -1) {
            occ_skill(player, "lore magic",       75);
            occ_skill(player, "lore: demons & monsters", 65);
            occ_skill(player, "fly",              98);
            do_hth(player, "dragon");
        } else if(strsrch(s, "vampire") != -1) {
            occ_skill(player, "prowl",            65);
            occ_skill(player, "seduction",        60);
            do_hth(player, "vampire");
        } else if(strsrch(s, "faerie") != -1 || strsrch(s, "fairy") != -1) {
            occ_skill(player, "lore magic",       55);
            occ_skill(player, "prowl",            60);
            do_hth(player, "basic");
        } else if(s == "godling") {
            occ_skill(player, "wp energy pistol",           98);
            occ_skill(player, "wp energy rifle",            98);
            occ_skill(player, "wp heavy weapons",           98);
            occ_skill(player, "wp knife",                   98);
            occ_skill(player, "wp sword",                   98);
            occ_skill(player, "wp vibroblade",              98);
            occ_skill(player, "wp blunt",                   98);
            occ_skill(player, "wp chain",                   98);
            occ_skill(player, "wp paired weapons",          98);
            occ_skill(player, "wp rifle",                   98);
            occ_skill(player, "wp archery",                 98);
            occ_skill(player, "pilot automobile",           98);
            occ_skill(player, "pilot hovercraft",           98);
            occ_skill(player, "pilot hovercycle",           98);
            occ_skill(player, "pilot power armor",          98);
            occ_skill(player, "pilot robot",                98);
            occ_skill(player, "pilot glitter boy",          98);
            occ_skill(player, "pilot jet pack",             98);
            occ_skill(player, "pilot boat",                 98);
            occ_skill(player, "pilot submersible",          98);
            occ_skill(player, "radio basic",                98);
            occ_skill(player, "computer operation",         98);
            occ_skill(player, "computer programming",       98);
            occ_skill(player, "basic electronics",          98);
            occ_skill(player, "advanced electronics",       98);
            occ_skill(player, "read sensory equipment",     98);
            occ_skill(player, "weapon systems",             98);
            occ_skill(player, "electronic countermeasures", 98);
            occ_skill(player, "mechanical engineer",        98);
            occ_skill(player, "robot mechanics",            98);
            occ_skill(player, "weapons engineer",           98);
            occ_skill(player, "electrical engineer",        98);
            occ_skill(player, "first aid",                  98);
            occ_skill(player, "paramedic",                  98);
            occ_skill(player, "medical doctor",             98);
            occ_skill(player, "holistic medicine",          98);
            occ_skill(player, "biology",                    98);
            occ_skill(player, "chemistry",                  98);
            occ_skill(player, "pathology",                  98);
            occ_skill(player, "wilderness survival",        98);
            occ_skill(player, "land navigation",            98);
            occ_skill(player, "tracking",                   98);
            occ_skill(player, "camouflage",                 98);
            occ_skill(player, "hunting",                    98);
            occ_skill(player, "fishing",                    98);
            occ_skill(player, "swimming",                   98);
            occ_skill(player, "climbing",                   98);
            occ_skill(player, "running",                    98);
            occ_skill(player, "navigation",                 98);
            occ_skill(player, "detect ambush",              98);
            occ_skill(player, "detect concealment",         98);
            occ_skill(player, "intelligence",               98);
            occ_skill(player, "surveillance",               98);
            occ_skill(player, "pick locks",                 98);
            occ_skill(player, "pick pockets",               98);
            occ_skill(player, "safe-cracking",              98);
            occ_skill(player, "forgery",                    98);
            occ_skill(player, "disguise",                   98);
            occ_skill(player, "impersonation",              98);
            occ_skill(player, "streetwise",                 98);
            occ_skill(player, "gambling",                   98);
            occ_skill(player, "concealment",                98);
            occ_skill(player, "prowl",                      98);
            occ_skill(player, "interrogation",              98);
            occ_skill(player, "tactics",                    98);
            occ_skill(player, "military etiquette",         98);
            occ_skill(player, "demolitions",                98);
            occ_skill(player, "boxing",                     98);
            occ_skill(player, "gymnastics",                 98);
            occ_skill(player, "acrobatics",                 98);
            occ_skill(player, "body building",              98);
            occ_skill(player, "meditation",                 98);
            occ_skill(player, "athletics",                  98);
            occ_skill(player, "lore magic",                 98);
            occ_skill(player, "lore demons and monsters",   98);
            occ_skill(player, "lore rifts and dimensions",  98);
            occ_skill(player, "lore psychic",               98);
            occ_skill(player, "lore spirits",               98);
            occ_skill(player, "research",                   98);
            occ_skill(player, "salvage",                    98);
            occ_skill(player, "horsemanship",               98);
            occ_skill(player, "seduction",                  98);
            occ_skill(player, "identify plants",            98);
            occ_skill(player, "barter",                     98);
            occ_skill(player, "appraise goods",             98);
            occ_skill(player, "black market",               98);
            occ_skill(player, "fly",                        98);
            do_hth(player, "dragon");
        } else {
            occ_skill(player, "wp energy pistol", 50);
            occ_skill(player, "wp energy rifle",  50);
            do_hth(player, "basic");
        }
        break;

    case "forger":
        occ_skill(player, "forgery",            55);
        occ_skill(player, "disguise",           40);
        occ_skill(player, "streetwise",         46);
        occ_skill(player, "computer operation", 45);
        occ_skill(player, "surveillance",       35);
        do_hth(player, "basic");
        break;

    case "freelance spy":
        occ_skill(player, "disguise",           45);
        occ_skill(player, "surveillance",       50);
        occ_skill(player, "pick locks",         35);
        occ_skill(player, "radio basic",        55);
        occ_skill(player, "streetwise",         40);
        occ_skill(player, "prowl",              40);
        do_hth(player, "basic");
        break;

    case "iss peacekeeper":
        occ_skill(player, "military etiquette", 60);
        occ_skill(player, "radio basic",        55);
        occ_skill(player, "first aid",          50);
        occ_skill(player, "detect ambush",      45);
        occ_skill(player, "wp energy pistol",   65);
        occ_skill(player, "streetwise",         35);
        do_hth(player, "expert");
        break;

    case "iss specter":
        occ_skill(player, "disguise",           55);
        occ_skill(player, "prowl",              50);
        occ_skill(player, "streetwise",         50);
        occ_skill(player, "surveillance",       55);
        occ_skill(player, "radio basic",        50);
        occ_skill(player, "pick locks",         35);
        do_hth(player, "basic");
        break;

    case "pirate (s.a.)":
    case "pirate":
        occ_skill(player, "pilot boat",         65);
        occ_skill(player, "swimming",           55);
        occ_skill(player, "navigation",         50);
        occ_skill(player, "wp sword",           60);
        occ_skill(player, "streetwise",         45);
        do_hth(player, "expert");
        break;

    case "sailor (s.a.)":
    case "sailor":
        occ_skill(player, "pilot boat",         72);
        occ_skill(player, "swimming",           60);
        occ_skill(player, "navigation",         55);
        occ_skill(player, "radio basic",        50);
        occ_skill(player, "first aid",          40);
        do_hth(player, "basic");
        break;

    case "professional thief":
        occ_skill(player, "pick locks",         55);
        occ_skill(player, "pick pockets",       50);
        occ_skill(player, "prowl",              50);
        occ_skill(player, "concealment",        40);
        occ_skill(player, "streetwise",         50);
        occ_skill(player, "climbing",           45);
        do_hth(player, "basic");
        break;

    case "gifted gypsy":
        occ_skill(player, "lore magic",         55);
        occ_skill(player, "streetwise",         45);
        occ_skill(player, "disguise",           40);
        occ_skill(player, "holistic medicine",  35);
        occ_skill(player, "prowl",              35);
        do_hth(player, "basic");
        break;

    case "rogue scholar":
        occ_skill(player, "computer operation", 0);
        occ_skill(player, "research", 0);
        occ_skill(player, "lore magic", 0);
        occ_skill(player, "lore rifts and dimensions", 0);
        do_hth(player, "basic");
        break;

    case "rogue scientist":
        occ_skill(player, "computer operation", 0);
        occ_skill(player, "research", 0);
        occ_skill(player, "biology", 0);
        occ_skill(player, "chemistry", 0);
        occ_skill(player, "first aid", 0);
        do_hth(player, "basic");
        break;

    case "cs ranger":
        occ_skill(player, "first aid", 0);
        occ_skill(player, "hunting", 0);
        occ_skill(player, "land navigation", 0);
        occ_skill(player, "military etiquette", 0);
        occ_skill(player, "radio basic", 0);
        occ_skill(player, "wilderness survival", 0);
        occ_skill(player, "wp energy pistol", 0);
        occ_skill(player, "wp energy rifle", 0);
        occ_skill(player, "wp one ancient", 0);
        do_hth(player, "basic");
        break;

    case "cs military specialist":
        occ_skill(player, "first aid", 0);
        occ_skill(player, "military etiquette", 0);
        occ_skill(player, "radio basic", 0);
        occ_skill(player, "detect ambush", 0);
        occ_skill(player, "tactics", 0);
        occ_skill(player, "electronic countermeasures", 0);
        occ_skill(player, "weapon systems", 0);
        occ_skill(player, "wp energy pistol", 0);
        occ_skill(player, "wp energy rifle", 0);
        occ_skill(player, "wp heavy military weapons", 0);
        do_hth(player, "expert");
        break;

    case "merc soldier":
        occ_skill(player, "first aid", 0);
        occ_skill(player, "military etiquette", 0);
        occ_skill(player, "radio basic", 0);
        occ_skill(player, "wp two ancient", 0);
        occ_skill(player, "wp three modern", 0);
        do_hth(player, "basic");
        break;

    case "special forces (merc)":
        occ_skill(player, "demolitions", 0);
        occ_skill(player, "first aid", 0);
        occ_skill(player, "detect ambush", 0);
        occ_skill(player, "intelligence", 0);
        occ_skill(player, "climbing", 0);
        occ_skill(player, "swimming", 0);
        occ_skill(player, "wilderness survival", 0);
        occ_skill(player, "military etiquette", 0);
        occ_skill(player, "radio basic", 0);
        occ_skill(player, "wp two ancient", 0);
        occ_skill(player, "wp three modern", 0);
        do_hth(player, "commando");
        break;

    case "master assassin":
        occ_skill(player, "disguise", 0);
        occ_skill(player, "impersonation", 0);
        occ_skill(player, "concealment", 0);
        occ_skill(player, "prowl", 0);
        occ_skill(player, "pick locks", 0);
        occ_skill(player, "surveillance", 0);
        occ_skill(player, "intelligence", 0);
        occ_skill(player, "tracking", 0);
        occ_skill(player, "forgery", 0);
        occ_skill(player, "wp two ancient", 0);
        occ_skill(player, "wp two modern", 0);
        do_hth(player, "martial arts");
        break;

    case "sunaj assassin":
        occ_skill(player, "detect ambush", 0);
        occ_skill(player, "intelligence", 0);
        occ_skill(player, "tracking", 0);
        occ_skill(player, "surveillance systems", 0);
        occ_skill(player, "disguise", 0);
        occ_skill(player, "impersonation", 0);
        occ_skill(player, "prowl", 0);
        occ_skill(player, "detect concealment", 0);
        do_hth(player, "expert");
        break;

    case "robot pilot":
        occ_skill(player, "pilot robot combat elite", 0);
        occ_skill(player, "pilot two vehicles of choice", 0);
        occ_skill(player, "computer operation", 0);
        occ_skill(player, "read sensory equipment", 0);
        occ_skill(player, "radio basic", 0);
        occ_skill(player, "weapon systems", 0);
        occ_skill(player, "military etiquette", 0);
        occ_skill(player, "electronic countermeasures", 0);
        do_hth(player, "expert");
        break;

    case "cyber-doc":
        occ_skill(player, "biology", 0);
        occ_skill(player, "chemistry", 0);
        occ_skill(player, "medical doctor", 0);
        occ_skill(player, "pathology", 0);
        occ_skill(player, "computer operation", 0);
        occ_skill(player, "first aid", 0);
        do_hth(player, "basic");
        break;

    case "borg":
        occ_skill(player, "military etiquette", 0);
        occ_skill(player, "radio basic", 0);
        occ_skill(player, "read sensory equipment", 0);
        occ_skill(player, "weapon systems", 0);
        occ_skill(player, "wp energy pistol", 0);
        occ_skill(player, "wp energy rifle", 0);
        occ_skill(player, "wp heavy military weapons", 0);
        do_hth(player, "commando");
        break;

    case "air warlock":
        occ_skill(player, "lore magic", 0);
        occ_skill(player, "wilderness survival", 0);
        occ_skill(player, "meditation", 0);
        occ_skill(player, "holistic medicine", 0);
        do_hth(player, "basic");
        break;

    case "nega-psychic":
        occ_skill(player, "detect ambush", 0);
        occ_skill(player, "intelligence", 0);
        occ_skill(player, "lore magic", 0);
        occ_skill(player, "lore psychic", 0);
        occ_skill(player, "meditation", 0);
        occ_skill(player, "streetwise", 0);
        do_hth(player, "basic");
        break;

    case "atlantean nomad":
        occ_skill(player, "lore rifts and dimensions", 0);
        occ_skill(player, "lore magic", 0);
        occ_skill(player, "wilderness survival", 0);
        occ_skill(player, "detect ambush", 0);
        occ_skill(player, "intelligence", 0);
        do_hth(player, "basic");
        break;

    case "atlantean slave":
        occ_skill(player, "detect ambush", 0);
        occ_skill(player, "streetwise", 0);
        occ_skill(player, "lore magic", 0);
        occ_skill(player, "first aid", 0);
        occ_skill(player, "wilderness survival", 0);
        do_hth(player, "basic");
        break;

    case "ntset protector":
        occ_skill(player, "lore demons and monsters", 0);
        occ_skill(player, "lore magic", 0);
        occ_skill(player, "first aid", 0);
        occ_skill(player, "tracking", 0);
        occ_skill(player, "detect ambush", 0);
        occ_skill(player, "radio basic", 0);
        occ_skill(player, "wp energy pistol", 0);
        occ_skill(player, "wp energy rifle", 0);
        do_hth(player, "expert");
        break;

    case "smuggler":
        occ_skill(player, "concealment", 0);
        occ_skill(player, "streetwise", 0);
        occ_skill(player, "detect ambush", 0);
        occ_skill(player, "radio basic", 0);
        occ_skill(player, "barter", 0);
        occ_skill(player, "black market", 0);
        occ_skill(player, "wp energy pistol", 0);
        do_hth(player, "basic");
        break;

    case "royal knight":
    case "knight (europe)":
        occ_skill(player, "horsemanship", 0);
        occ_skill(player, "body building", 0);
        occ_skill(player, "climbing", 0);
        occ_skill(player, "first aid", 0);
        occ_skill(player, "lore magic", 0);
        occ_skill(player, "wp two ancient", 0);
        occ_skill(player, "wp two modern", 0);
        do_hth(player, "expert");
        break;

    case "cs technical officer":
        occ_skill(player, "computer operation", 0);
        occ_skill(player, "computer programming", 0);
        occ_skill(player, "basic electronics", 0);
        occ_skill(player, "advanced electronics", 0);
        occ_skill(player, "military etiquette", 0);
        occ_skill(player, "radio basic", 0);
        occ_skill(player, "wp energy pistol", 0);
        do_hth(player, "basic");
        break;

    case "tattooed man":
        occ_skill(player, "body building", 0);
        occ_skill(player, "running", 0);
        occ_skill(player, "boxing", 0);
        occ_skill(player, "lore magic", 0);
        occ_skill(player, "wilderness survival", 0);
        occ_skill(player, "wp two ancient", 0);
        occ_skill(player, "wp two modern", 0);
        do_hth(player, "commando");
        break;

    default:
        occ_skill(player, "wp energy pistol",     50);
        occ_skill(player, "wp energy rifle",      50);
        do_hth(player, "basic");
        break;
    }
}

/* ── Spells / psionics / PPE-ISP bonuses ─────────────────────────────────── */
/* Spells and psionics stored as semicolon-delimited env var strings. */
/* PPE/ISP bonuses added on top of OCC base values set during creation. */

/* "a;b" + "b;c" -> "a;b;c" (order kept, no duplicates). */
private string merge_list(string have, string add) {
    string *h, *a;
    int i;

    h = (have && sizeof(have)) ? explode(have, ";") : ({});
    a = (add && sizeof(add)) ? explode(add, ";") : ({});
    for(i = 0; i < sizeof(a); i++)
        if(sizeof(a[i]) && member_array(a[i], h) == -1) h += ({ a[i] });
    return implode(h, ";");
}

private void do_occ_spells(object player, string occ) {
    string s;
    string spells;
    string psionics;
    int ppe_bonus;
    int isp_bonus;

    s       = lower_case(occ);
    spells   = "";
    psionics = "";
    ppe_bonus = 0;
    isp_bonus = 0;

    switch(s) {
    case "ley line walker":
    case "ley line rifter":
        spells = "cloud of smoke;blinding flash;thunderclap;globe of daylight;levitation;magic net;energy bolt;sense evil;sense magic;armor of ithan";
        ppe_bonus = 30;
        break;

    case "mystic":
        spells = "sense evil;sense magic;heal wounds;light target;globe of daylight;windrush;swimasafish;armor of ithan";
        ppe_bonus = 20;
        isp_bonus = 30;
        break;

    case "mind melter":
        psionics = "telepathy;empathy;sense evil;sixth sense;object read;mind block;telekinesis;bio-regeneration";
        isp_bonus = 50;
        break;

    case "palmer":
        psionics = "telepathy;empathy;object read;sixth sense;detect psionics;mind block";
        isp_bonus = 40;
        break;

    case "palmer2":
        psionics = "telepathy;empathy;object read;sixth sense;detect psionics;mind block;clairvoyance;remote viewing;precognition";
        isp_bonus = 60;
        break;

    case "cyber-knight":
        psionics = "psi-sword;sense evil;empathy;sixth sense;mind block";
        isp_bonus = 30;
        break;

    case "crazy":
        psionics = "empathy;sixth sense;bio-regeneration;detect psionics";
        isp_bonus = 20;
        break;

    case "shifter":
    case "shaman":
        spells = "sense evil;sense magic;dimensional pocket;call familiar";
        break;

    case "techno-wizard":
        spells = "sense magic;energy bolt;armor of ithan";
        ppe_bonus = 10;
        break;

    case "necromancer":
        spells = "sense evil;sense magic;energy bolt";
        ppe_bonus = 15;
        break;

    case "sunaj assassin":
        ppe_bonus = 30;
        break;

    case "tattoo warrior":
        ppe_bonus = 40;
        break;

    case "tattooed man":
        ppe_bonus = 30;
        break;
    }

    /* Merged, never replaced: a post-creation OCC must not wipe racial or
       learned powers. At creation the lists are still empty here, so the
       result is the same as before. */
    if(sizeof(spells))
        player->setenv("known_spells",
            merge_list((string)player->getenv("known_spells"), spells));
    if(sizeof(psionics))
        player->setenv("known_psionics",
            merge_list((string)player->getenv("known_psionics"), psionics));
    if(ppe_bonus > 0) {
        player->set_stats("PPE",     (int)player->query_stats("PPE")     + ppe_bonus);
        player->set_stats("max_PPE", (int)player->query_stats("max_PPE") + ppe_bonus);
    }
    if(isp_bonus > 0) {
        player->set_stats("ISP",     (int)player->query_stats("ISP")     + isp_bonus);
        player->set_stats("max_ISP", (int)player->query_stats("max_ISP") + isp_bonus);
    }
}

string *query_occ_spell_grant(string occ) {
    string s;

    s = lower_case(occ ? occ : "");
    switch(s) {
    case "ley line walker":
    case "ley line rifter":
        return explode("cloud of smoke;blinding flash;thunderclap;globe of daylight;"
            "levitation;magic net;energy bolt;sense evil;sense magic;armor of ithan", ";");
    case "mystic":
        return explode("sense evil;sense magic;heal wounds;light target;"
            "globe of daylight;windrush;swimasafish;armor of ithan", ";");
    case "shifter":
    case "shaman":
        return explode("sense evil;sense magic;dimensional pocket;call familiar", ";");
    case "techno-wizard":
        return explode("sense magic;energy bolt;armor of ithan", ";");
    case "necromancer":
        return explode("sense evil;sense magic;energy bolt", ";");
    default:
        return ({});
    }
}

string *query_occ_psionic_grant(string occ) {
    string s;

    s = lower_case(occ ? occ : "");
    switch(s) {
    case "mind melter":
        return explode("telepathy;empathy;sense evil;sixth sense;object read;"
            "mind block;telekinesis;bio-regeneration", ";");
    case "cyber-knight":
        return explode("psi-sword;sense evil;empathy;sixth sense;mind block", ";");
    case "crazy":
        return explode("empathy;sixth sense;bio-regeneration;detect psionics", ";");
    default:
        return ({});
    }
}

string *query_race_spell_grant(string race) {
    string r;

    r = lower_case(race ? race : "");
    switch(r) {
    case "godling":
        return (string *)RIFTS_SPELLS_D->query_all_spells();
    case "great horned dragon":
        return explode("globe of daylight;blinding flash;cloud of smoke;levitation;magic net;"
            "thunderclap;fire ball;invisibility simple;carpet of adhesion;"
            "fire bolt;armor of ithan;energy field;shadow meld;fly;impervious to energy", ";");
    case "fire dragon":
    case "ice dragon":
    case "thunder lizard dragon":
        return explode("globe of daylight;blinding flash;cloud of smoke;levitation;magic net;"
            "fire ball;fire bolt;armor of ithan;fly", ";");
    case "dragon hatchling":
        return explode("globe of daylight;blinding flash;cloud of smoke;levitation", ";");
    default:
        return ({});
    }
}

string *query_race_psionic_grant(string race) {
    string r;

    r = lower_case(race ? race : "");
    switch(r) {
    case "godling":
        return (string *)RIFTS_PSIONICS_D->query_all_psionics();
    case "mind melter":
        return explode("telepathy;empathy;sense evil;sixth sense;object read;mind block;telekinesis", ";");
    case "burster":
        return explode("pyrokinesis;pyrokinesis bolt;bio-regeneration;sixth sense", ";");
    case "great horned dragon":
        return explode("telepathy;mind block;telekinesis;empathy;object read;sense evil", ";");
    case "wild psi-stalker":
    case "cs psi-stalker":
        return explode("mind block;object read;sense evil;sixth sense", ";");
    default:
        return ({});
    }
}

private void do_race_spells(object player, string race) {
    string existing;
    string spells;
    string *grants;
    int ppe_base;

    grants = query_race_spell_grant(race);
    if(!grants || !sizeof(grants)) return;
    spells = implode(grants, ";");
    ppe_base = 0;
    switch(lower_case(race)) {
    case "great horned dragon":
        ppe_base = 200;
        break;
    case "fire dragon":
    case "ice dragon":
    case "thunder lizard dragon":
        ppe_base = 100;
        break;
    case "dragon hatchling":
        ppe_base = 40;
        break;
    default:
        break;
    }

    existing = (string)player->getenv("known_spells");
    if(existing && sizeof(existing))
        player->setenv("known_spells", existing + ";" + spells);
    else
        player->setenv("known_spells", spells);
    if(ppe_base > 0) {
        player->set_stats("PPE", ppe_base);
        player->set_stats("max_PPE", ppe_base);
    }
}

private void do_race_psionics(object player, string race) {
    string existing;
    string add;
    string *grants;
    int isp_bonus;

    grants = query_race_psionic_grant(race);
    if(!grants || !sizeof(grants)) return;
    add = implode(grants, ";");
    existing = (string)player->getenv("known_psionics");
    if(!existing) existing = "";
    isp_bonus = 0;
    switch(lower_case(race)) {
    case "mind melter":
        isp_bonus = 50;
        break;
    case "burster":
        isp_bonus = 20;
        break;
    case "great horned dragon":
        isp_bonus = 40;
        break;
    case "wild psi-stalker":
    case "cs psi-stalker":
        isp_bonus = 20;
        break;
    default:
        break;
    }

    if(sizeof(existing))
        player->setenv("known_psionics", existing + ";" + add);
    else
        player->setenv("known_psionics", add);
    if(isp_bonus > 0) {
        player->set_stats("ISP",     (int)player->query_stats("ISP")     + isp_bonus);
        player->set_stats("max_ISP", (int)player->query_stats("max_ISP") + isp_bonus);
    }
}

/* Atlantean starting tattoos
   Grant 2 starting tattoos based on OCC. Only for Atlantean race (or Sunaj). */

private void do_atlantean_tattoos(object player, string occ, string race) {
    string t1_name, t1_loc;
    string t2_name, t2_loc;
    int cur_ppe;

    if(strsrch(lower_case(race), "atlantean") == -1 &&
       lower_case(occ) != "sunaj assassin" &&
       lower_case(occ) != "tattoo warrior" &&
       lower_case(occ) != "tattooed man") return;
    /* Ensure atlantean-race tattoo users have at least 20 PPE if OCC set none. */
    cur_ppe = (int)player->query_stats("PPE");
    if(cur_ppe < 20) {
        player->set_stats("PPE",     20);
        player->set_stats("max_PPE", 20);
    }

    t1_name = "";
    t1_loc  = "";
    t2_name = "";
    t2_loc  = "";

    switch(lower_case(occ)) {
    case "atlantean nomad":
        t1_name = "flaming sword";
        t1_loc  = "right forearm";
        t2_name = "armor of ithan";
        t2_loc  = "chest";
        break;
    case "atlantean slave":
        t1_name = "globe of daylight";
        t1_loc  = "face";
        t2_name = "eyes of the wolf";
        t2_loc  = "left forearm";
        break;
    case "sunaj assassin":
        t1_name = "shadow meld";
        t1_loc  = "back";
        t2_name = "flaming sword";
        t2_loc  = "right forearm";
        break;
    case "tattoo warrior":
        /* Tattoo warriors get 4 tattoos: two weapons, one armor, one power */
        catch(TATTOO_D->grant_tattoo(player, "flaming sword",
            "right forearm"));
        catch(TATTOO_D->grant_tattoo(player, "spear",
            "left forearm"));
        catch(TATTOO_D->grant_tattoo(player, "armor of ithan",
            "chest"));
        catch(TATTOO_D->grant_tattoo(player, "globe of daylight",
            "face"));
        return;
    default:
        t1_name = "flaming sword";
        t1_loc  = "right forearm";
        t2_name = "dragon";
        t2_loc  = "back";
        break;
    }

    if(strlen(t1_name) > 0)
        catch(TATTOO_D->grant_tattoo(player, t1_name, t1_loc));
    if(strlen(t2_name) > 0)
        catch(TATTOO_D->grant_tattoo(player, t2_name, t2_loc));
}

/* ── Main entry point ───────────────────────────────────────────────────────
   Called from setter.c finish_creation(). */

void grant_starting_package(object player) {
    string occ;
    string race;

    if(!player) return;
    occ  = (string)player->getenv("rifts_occ");
    race = (string)player->query_race();
    if(!occ)  occ  = "none";
    if(!race) race = "";

    give_item(player, "id_card.c");
    give_equip(player, occ);
    auto_wear_power_armor(player, occ);
    do_base_skills(player);
    do_occ_skills(player, occ, race);
    do_occ_spells(player, occ);
    do_race_spells(player, race);
    do_race_psionics(player, race);
    do_atlantean_tattoos(player, occ, race);
    if(strsrch(lower_case(race), "dragon") != -1) {
        player->set_property("dragon_sized", 1);
        player->set_property("current_form", race);
    }
    catch(FACTION_D->apply_race_defaults(player));
    call_out("deferred_equip_start", 2, player);
}

/* grant_race_package -- public entry for backfill tool.
   Grants race spells and psionics only, without re-giving equipment or
   OCC skills. Safe to call on an existing character. */
void grant_race_package(object player) {
    string race;

    if(!player) return;
    race = (string)player->query_race();
    if(!race) return;
    do_race_spells(player, race);
    do_race_psionics(player, race);
}

/* grant_occ_skills -- public wrapper for backfill tool.
   Grants OCC-based skills only, using the player's stored OCC and race. */
void grant_occ_skills(object player) {
    string occ;
    string race;

    if(!player) return;
    occ  = (string)player->getenv("rifts_occ");
    race = (string)player->query_race();
    if(!occ)  occ  = "none";
    if(!race) race = "";
    do_occ_skills(player, occ, race);
}

/* Sunaj Assassin starting kit. Called ONLY by /cmds/mortal/_clan.c when an
   Atlantean joins Aerihman. One deliberate kit, replacing the generic
   assassin kit: exactly one suit of Sunaj Assassin armor, two vibro knives,
   2d6 x 100 credits, plus Sunaj OCC skills and the Sunaj PPE bonus.
   Guarded by the sunaj_kit_given env so it can never be granted twice
   (clan leave + rejoin does not re-grant). Returns 1 if granted, 0 if it
   was already given. */
/* Give one kit item. A post-chargen character may already be carrying a
   full load, and give_item() silently loses anything that fails to move,
   so here an item that is too heavy is left at the player's feet. */
private void give_kit_item(object player, string file) {
    object ob;

    ob = clone_object(EQ_PATH + file);
    if(!ob) return;
    if((int)ob->move(player) == 0) return;
    if(environment(player) && (int)ob->move(environment(player)) == 0) {
        tell_object(player, "You are carrying too much to take " +
            (string)ob->query_short() + ". It is left at your feet.\n");
        return;
    }
    ob->remove();
}

int grant_sunaj_kit(object player) {
    string race;
    int credits;

    if(!player) return 0;
    if((string)player->getenv("sunaj_kit_given") == "1") return 0;
    player->setenv("sunaj_kit_given", "1");
    race = (string)player->query_race();
    if(!race) race = "";
    give_kit_item(player, "sunaj_assassin_armor.c");
    give_kit_item(player, "vibro_knife.c");
    give_kit_item(player, "vibro_knife.c");
    /* Credits live on the player. give_credits() is not used here: a new
       credcard only transfers its value when the balance is 0, which is
       never true after chargen, so the credits would be lost. */
    credits = (random(6)+1 + random(6)+1) * 100;
    player->add_money("credits", credits);
    tell_object(player, "Your credcard is credited with " + credits +
        " credits.\n");
    do_occ_skills(player, "sunaj assassin", race);
    do_occ_spells(player, "sunaj assassin");
    call_out("deferred_wear_armor", 1, player, "sunaj assassin armor");
    return 1;
}

/* grant_occ_package -- called when OCC changes post-creation.
   Grants equipment, OCC skills, and OCC spells without tattoo or race grants.
   Not used for Sunaj Assassin: _clan.c calls grant_sunaj_kit() instead. */
void grant_occ_package(object player) {
    string occ;
    string race;

    if(!player) return;
    occ  = (string)player->getenv("rifts_occ");
    race = (string)player->query_race();
    if(!occ)  occ  = "none";
    if(!race) race = "";
    give_equip(player, occ);
    auto_wear_power_armor(player, occ);
    do_occ_skills(player, occ, race);
    do_occ_spells(player, occ);
}

/* ── Post-creation OCC assignment (occ-assign-20261121) ─────────────────────
   The only route for giving an OCC to a finished character. Called by the
   RP-Wiz skill tool (option 8) and admin 'setocc'. Grants ONLY the OCC part:
   flags, PPE/ISP base (raised, never lowered), OCC base skills and OCC
   skill package (existing skills are never overwritten), OCC spells and
   psionics (merged), the OCC equipment and starting credits (added to the
   balance), and power armour auto-wear. It never gives the ID card, the
   no-OCC base kit, base skills, racial powers or tattoos again, never
   changes attributes and never removes anything. Eligibility and the
   one-OCC rule come from OCC_D->query_assign_refusal(). The occ_assigned
   flag is set before anything is granted, so a repeat can never grant twice.
   Returns ([ "ok": 1|0, "lines": ({ report lines }) ]). */
private int assign_caller_ok() {
    object tp;
    string pob;

    pob = previous_object() ? base_name(previous_object()) : "";
    tp = this_player();
    if(!tp || !userp(tp) || !creatorp(tp)) return 0;
    if(pob == "/cmds/adm/_setocc") return admin_wizp(tp);
    if(pob == "/domains/adm/wiz_tools/rp_skill_tool")
        return admin_wizp(tp) || rp_wizp(tp) || domain_wizp(tp);
    if(pob == "/daemon/studio_d")
        return (admin_wizp(tp) || rp_wizp(tp)) &&
            has_wiz_tool(tp, "rp_skill_tool");
    return 0;
}

private void raise_pool(object player, string pool, int target) {
    int oldmax;

    oldmax = (int)player->query_stats("max_" + pool);
    if(target <= oldmax) return;
    player->set_stats("max_" + pool, target);
    player->set_stats(pool, (int)player->query_stats(pool) + target - oldmax);
}

mapping assign_occ(object player, string occ) {
    mapping data, wpc;
    string why, race, flagstr, equip, *flags, *have, *before, *after;
    string *bskills, *lines, *plines, *gained, *todo, spells0, psi0, hth0;
    int i, me, lvl, ppe0, isp0;

    if(!assign_caller_ok())
        return ([ "ok": 0, "lines": ({ "Not authorized. Nothing was changed." }) ]);
    if(!player || !occ)
        return ([ "ok": 0, "lines": ({ "No player or OCC. Nothing was changed." }) ]);
    occ = lower_case(occ);
    why = (string)OCC_D->query_assign_refusal(occ, player);
    if(why) return ([ "ok": 0, "lines": ({ why, "Nothing was changed." }) ]);
    data = (mapping)OCC_D->query_occ(occ);
    race = (string)player->query_race();
    if(!race) race = "";
    lines = ({});
    todo = ({});
    before = (string *)player->query_all_skills();
    spells0 = (string)player->getenv("known_spells");
    psi0 = (string)player->getenv("known_psionics");
    ppe0 = (int)player->query_stats("max_PPE");
    isp0 = (int)player->query_stats("max_ISP");

    /* Guard first. */
    player->setenv("occ_assigned", occ);
    player->setenv("occ_assigned_at", sprintf("%d", time()));
    player->setenv("occ_assigned_by", (string)this_player()->query_name());
    player->setenv("rifts_occ", occ);
    player->set_class(occ);

    flags = (string *)data["flags"];
    if(!flags) flags = ({});
    player->setenv("rifts_occ_flags", implode(flags, ","));
    flagstr = (string)player->getenv("rifts_flags");
    have = (flagstr && sizeof(flagstr)) ? explode(flagstr, ",") : ({});
    for(i = 0; i < sizeof(flags); i++)
        if(member_array(flags[i], have) == -1) have += ({ flags[i] });
    if(sizeof(have)) player->setenv("rifts_flags", implode(have, ","));

    /* Creation formula: OCC base + ME, now only ever raising the pool. */
    me = (int)player->query_stats("ME");
    if((int)data["ppe_base"] > 0)
        raise_pool(player, "PPE", (int)data["ppe_base"] + me);
    if((int)data["isp_base"] > 0)
        raise_pool(player, "ISP", (int)data["isp_base"] + me);
    lvl = (int)data["ppe_per_level"];
    if(lvl > (int)player->query_stats("PPE_per_level"))
        player->set_stats("PPE_per_level", lvl);
    lvl = (int)data["isp_per_level"];
    if(lvl > (int)player->query_stats("ISP_per_level"))
        player->set_stats("ISP_per_level", lvl);

    equip = (string)data["starting_equipment"];
    if(equip && sizeof(equip)) player->setenv("rifts_equipment", equip);

    bskills = (string *)data["base_skills"];
    if(bskills && sizeof(bskills)) {
        if(!player->getenv("rifts_skills"))
            player->setenv("rifts_skills", implode(bskills, ";"));
        /* Hand-to-hand entries are left out here: the OCC skill package
           (do_hth below) applies the OCC's hand-to-hand exactly once; the
           list's own entry is used only if the package has none. */
        RIFTS_SKILLS_D->apply_occ_skills(player,
            filter(bskills, (: strsrch(lower_case($1), "hand-to-hand") == -1 :)));
        wpc = (mapping)RIFTS_SKILLS_D->query_wp_choice_counts(bskills);
        if(wpc["ancient"] || wpc["modern"])
            todo += ({ sprintf("W.P. choices from the OCC list (%d ancient, "
                "%d modern): grant them with option 3", wpc["ancient"],
                wpc["modern"]) });
    }

    __Assigning = 1;
    __Given = ({});
    __Credits = 0;
    __NoKit = 0;
    catch(give_equip(player, occ));
    hth0 = (string)player->getenv("rifts_hth");
    __HthCalls = 0;
    catch(do_occ_skills(player, occ, race));
    __Assigning = 0;
    /* An OCC whose package has no hand-to-hand still gets the one named in
       its skill list, once. */
    if(!__HthCalls && bskills && sizeof(bskills))
        RIFTS_SKILLS_D->apply_occ_skills(player,
            filter(bskills, (: strsrch(lower_case($1), "hand-to-hand") != -1 :)));
    /* The OCC's hand-to-hand replaces the creation one: do_hth SETS the
       bonus (set_hth_bonus), so nothing stacks and nothing is subtracted. */
    if(__HthCalls > 0 && lower_case((string)player->getenv("rifts_hth") || "") !=
       lower_case(hth0 || ""))
        lines += ({ "Hand to hand: " + (hth0 ? hth0 : "none") + " -> " +
            (string)player->getenv("rifts_hth") });
    auto_wear_power_armor(player, occ);
    do_occ_spells(player, occ);

    after = (string *)player->query_all_skills();
    gained = after - before;
    lines = ({ "OCC: " + capitalize(occ) }) + lines;
    lines += ({ "Skills added (" + sizeof(gained) + "): " +
        (sizeof(gained) ? implode(gained, ", ") : "none") });
    if((string)player->getenv("known_spells") != spells0)
        lines += ({ "Spells now: " + (string)player->getenv("known_spells") });
    if((string)player->getenv("known_psionics") != psi0)
        lines += ({ "Psionics now: " + (string)player->getenv("known_psionics") });
    if((int)player->query_stats("max_PPE") != ppe0)
        lines += ({ "PPE maximum " + ppe0 + " -> " +
            (int)player->query_stats("max_PPE") });
    if((int)player->query_stats("max_ISP") != isp0)
        lines += ({ "ISP maximum " + isp0 + " -> " +
            (int)player->query_stats("max_ISP") });
    lines += ({ "Equipment: " + (sizeof(__Given) ? implode(__Given, ", ") :
        (__NoKit ? "none (no equipment is defined for this OCC)" : "none")) });
    lines += ({ "Credits added: " + __Credits });
    if((int)data["occ_skill_picks"] > 0 || (int)data["secondary_skills"] > 0)
        todo += ({ sprintf("OCC elective picks (%d) and secondary skills (%d) "
            "are not chosen automatically: grant them with option 3",
            (int)data["occ_skill_picks"], (int)data["secondary_skills"]) });
    if(strsrch(lower_case(race), "atlantean") != -1 || occ == "tattoo warrior" ||
       occ == "tattooed man")
        todo += ({ "OCC tattoos are not granted here (starting tattoos were "
            "given at creation): use the tattoo gun if needed" });
    plines = lines[1..];
    if(sizeof(todo)) lines += ({ "Not granted automatically:" }) +
        map(todo, (: "  " + $1 :));
    __Given = ({});
    catch(player->save_player((string)player->query_name()));
    catch(log_file("rp_wizard/occ", sprintf("%s %s assigned OCC '%s' to %s "
        "(%s): skills +%d, credits +%d\n", ctime(time()),
        (string)this_player()->query_name(), occ,
        (string)player->query_name(), race, sizeof(gained), __Credits)));
    return ([ "ok": 1, "lines": lines, "player": plines ]);
}
