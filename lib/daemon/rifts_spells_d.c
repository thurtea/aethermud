/* /daemon/rifts_spells_d.c */
/* Palladium Rifts spell definitions and effect dispatch. */

#include <daemons.h>

/* ── Spell data ────────────────────────────────────────────────────────────── */
/* Returns mapping with keys: ppe_cost, duration(s), range, effect, desc. */
/* Returns 0 if spell is unknown. */

private int fire_fed(object room);   /* guidespells2-20261210: defined with Fuel Flame */
private string obj_name(object ob);  /* guidespells2-20261210 */

string normalize_spell_name(string name) {
    string n;

    if(!name) return "";
    n = lower_case(name);
    switch(n) {
    case "invis":
    case "invisibility":
        return "invisibility simple";
    case "armorofithan":
    case "armor_of_ithan":
    case "ithan":
        return "armor of ithan";
    case "goe":
        return "globe of daylight";
    case "magicnet":
        return "magic net";
    case "paralysis: lesser":      /* guidespells1-20261210: the guide's own spelling */
    case "lesser paralysis":
        return "paralysis lesser";
    case "impervious fire":
    case "impervious to fire":
        return "impervious to fire";
    case "impervious cold":
    case "impervious to cold":
        return "impervious to cold";
    case "breath of life":
        return "breath of life";
    case "heavy darkness":
        return "heavy darkness";
    case "words of truth":
        return "words of truth";
    case "see invisible":
    case "see the invisible spell":
        return "see invisible";
    case "animate dead":
        return "animate dead";
    case "constrain being":
        return "constrain being";
    case "astral projection":
        return "astral projection";
    case "detect concealment":
        return "detect concealment";
    case "fingers of wind":             /* guidespells3-20261211 */
        return "fingers of the wind";
    case "swim as a fish: superior":
    case "swim as a fish (superior)":
    case "swim as a fish - superior":
    case "superior swim as a fish":
        return "swim as a fish superior";
    case "fools gold":                  /* guidespells2-20261210 */
    case "fool's gold":
        return "fool's gold";
    case "ley line transmission":
    case "transmission":
        return "ley line transmission";
    case "mend wounds":
        return "mend wounds";
    case "sense danger":
        return "sense danger";
    case "mystic alarm":
        return "mystic alarm";
    case "slow movement":
        return "slow movement";
    case "detect poison":
        return "detect poison";
    /* magic1-20261202: the guide names this spell "Negate Poison/Toxin" (and "Negate Poisons/Toxins" in its index). */
    case "negate poison/toxin":
    case "negate poisons/toxins":
    case "negate poison":
    case "negate toxin":
        return "negate poison";
    default:
        return n;
    }
}

string query_spell_alias_hint(string name) {
    if(!name) return "";
    switch(lower_case(name)) {
    case "invisibility simple": return "invis";
    case "armor of ithan":      return "ithan";
    case "globe of daylight":   return "goe";
    default:                    return "";
    }
}

mapping query_spell(string name) {
    name = normalize_spell_name(name);
    switch(name) {
    case "globe of daylight":
        return ([ "ppe_cost":2, "duration":240, "range":"room",
                  "effect":"light", "desc":"Illuminates the area for 4 minutes." ]);
    case "sense evil":
        return ([ "ppe_cost":2, "duration":0, "range":"room",
                  "effect":"sense_evil", "desc":"Detects evil presences in the room." ]);
    case "sense magic":
        return ([ "ppe_cost":4, "duration":0, "range":"room",
                  "effect":"sense_magic", "desc":"Detects magical objects and beings." ]);
    case "thunderclap":
        return ([ "ppe_cost":4, "duration":0, "range":"room",
                  "effect":"stun", "desc":"Stuns all enemies in the room.  Save negates." ]);
    case "energy bolt":
        return ([ "ppe_cost":5, "duration":0, "range":"room",
                  "effect":"damage", "desc":"Hurls a bolt of magical energy.  1d6 MDC per level." ]);
    case "heal wounds":
        return ([ "ppe_cost":10, "duration":0, "range":"touch",
                  "effect":"heal", "desc":"Heals 1d8 SDC or 2d6 HP." ]); /* guide1-20261201: reference guide cost (line 6566) */
    case "light target":
        return ([ "ppe_cost":4, "duration":180, "range":"room",
                  "effect":"mark", "desc":"Marks target with magical light.  Cannot hide." ]);
    case "dimensional pocket":
        return ([ "ppe_cost":20, "duration":604800, "range":"self",
                  "effect":"pocket", "desc":"Creates extradimensional storage for 1 week." ]);
    case "call familiar":
        return ([ "ppe_cost":30, "duration":0, "range":"self",
                  "effect":"familiar", "desc":"Summons a small magical creature companion." ]);
    case "windrush":
        /* godcast-20261210 (owner 2026-12-10, replaces combatfeel's "single"): with no target it blasts the whole
           room; a named target gets it alone. */
        return ([ "ppe_cost":8, "duration":0, "range":"room",
                  "effect":"windrush", "desc":"A powerful gust blasts everyone else in the room, players included (or one named target), to random adjacent rooms." ]);
    case "swimasafish":
        return ([ "ppe_cost":6, "duration":600, "range":"self",
                  "effect":"swimasafish", "desc":"Allows breathing underwater and movement through water rooms for 10 minutes." ]);

    /* magic1-20261202: reference guide spells with complete values, nothing else.
       Superhuman Strength (guide 7208): self or others by touch, 2 melees per level, P.P.E. 10;
       P.S. to 30, P.E. to 24, +30 S.D.C. for the duration. Duration below is per level (2 melees = 30 s).
       Negate Poison/Toxin (guide 6975): self or by touch, instant, P.P.E. 5; ends poison in the bloodstream,
       damage already done is not reversed. */
    case "superhuman strength":
        return ([ "ppe_cost":10, "duration":30, "range":"touch",
                  "effect":"superhuman_strength",
                  "desc":"P.S. becomes 30, P.E. 24, and +30 S.D.C., for 2 melees per level." ]);
    case "negate poison":
        return ([ "ppe_cost":5, "duration":0, "range":"touch",
                  "effect":"negate_poison",
                  "desc":"Ends poison in the bloodstream. Damage already done is not reversed." ]);

    /* ── Level 1 spells ────────────────────────────────────────────────────── */
    case "cloud of smoke":
        return ([ "ppe_cost":2, "duration":120, "range":"room",
                  "effect":"smoke",
                  "desc":"Fills room with obscuring smoke. All combat rolls -2 strike." ]);
    case "blinding flash":
        return ([ "ppe_cost":1, "duration":0, "range":"single",
                  "effect":"blind",
                  "desc":"Blinds target 1d4 rounds. -10 strike/parry/dodge. Save vs magic negates." ]);
    case "levitation":
        return ([ "ppe_cost":5, "duration":180, "range":"self",
                  "effect":"levitate",
                  "desc":"Caster floats. Cannot be tripped or knocked down." ]);
    /* guidespells1-20261210 (owner 2026-12-10, Q12): guide spells of levels 2 to 5 that were missing. P.P.E., range,
       duration and save from the guide (lines in docs/owner-decisions.md); durations in seconds, per caster level
       (one melee = 15 s). Befuddle 6 and Heavy Breathing 5: the owner's 2026-12-09 cost decision. */
    case "befuddle":
        return ([ "ppe_cost":6, "duration":120, "range":"single", "effect":"befuddle",
                  "desc":"Confuses one target: -2 to strike, parry and dodge, attacks per melee halved. 8 melees per level. Standard save." ]);
    case "heavy breathing":
        return ([ "ppe_cost":5, "duration":75, "range":"single", "effect":"heavy_breathing",
                  "desc":"Frightful breathing around one target: 60% flee in terror, else -2 to strike, -1 to parry and dodge. 5 melees per level. Standard save." ]);
    case "float in air":
        return ([ "ppe_cost":5, "duration":150, "range":"touch", "effect":"float_air",
                  "desc":"Hovers a person a foot above the ground: -1 to strike, parry and dodge. 10 melees per level." ]);
    case "paralysis lesser":
        return ([ "ppe_cost":5, "duration":60, "range":"single", "effect":"paralysis_lesser",
                  "desc":"Paralyzes one leg of the target: cannot walk away, -2 to parry and dodge. 4 melees per level. Standard save. Not through M.D.C. body armor." ]);
    case "resist fire":
        return ([ "ppe_cost":6, "duration":300, "range":"touch", "effect":"resist_fire",
                  "desc":"Fire, normal and mystic, does half damage. 20 melees per level." ]);
    case "blind":
        return ([ "ppe_cost":6, "duration":60, "range":"single", "effect":"blind_spell",
                  "desc":"Blinds one target: -5 to strike, -10 to parry and dodge. 1 minute per level. Standard save. Not through M.D.C. body armor." ]);
    case "trance":
        return ([ "ppe_cost":10, "duration":300, "range":"single", "effect":"trance",
                  "desc":"A hypnotic daze: the target can do nothing and cannot fight. 5 minutes per level. Standard save. Not through M.D.C. body armor." ]);
    case "superhuman speed":
        return ([ "ppe_cost":10, "duration":60, "range":"touch", "effect":"superhuman_speed",
                  "desc":"+2 to parry and +6 to dodge. 1 minute per level." ]);
    /* guidespells2-20261210 (owner 2026-12-10): seven more guide spells. P.P.E., range, duration and save from the
       guide text: Climb 6846, Concealment 6853, Fuel Flame 6937, Fool's Gold 7061, Ley Line Transmission 7073,
       Seal 7103, Sleep 7203 (levels from the index at 6640). Durations in seconds per caster level. */
    case "climb":
        return ([ "ppe_cost":3, "duration":300, "range":"touch", "effect":"climb",
                  "desc":"Climb with almost inhuman skill: 98% on rough surfaces, 60% on smooth ones. Self or another. 5 minutes per level." ]);
    case "concealment":
        return ([ "ppe_cost":6, "duration":300, "range":"object", "effect":"concealment",
                  "desc":"Makes one small, non-living object unseen by anyone who fails a save. Broken when it is picked up, moved or wielded. 5 minutes per level." ]);
    case "fuel flame":
        return ([ "ppe_cost":5, "duration":0, "range":"room", "effect":"fuel_flame",
                  "desc":"Feeds an existing fire, doubling it. Instant." ]);
    case "fool's gold":
        return ([ "ppe_cost":10, "duration":300, "range":"object", "effect":"fools_gold",
                  "desc":"Makes one object appear to be made of gold; those who save see it is fool's gold. 20 melees per level." ]);
    case "ley line transmission":
        return ([ "ppe_cost":30, "duration":0, "range":"message", "effect":"ley_transmission", "free_target":1,
                  "desc":"Send a one-way message along a ley line to people on it, one per level. Both ends must stand on a ley line. A mind block stops it; telepaths may overhear." ]);
    case "seal":
        return ([ "ppe_cost":7, "duration":120, "range":"object", "effect":"seal", "free_target":1,
                  "desc":"Seals an exit or a container shut; nothing opens it. From level 4 every exit and container in the room. 8 melees per level." ]);
    case "sleep":
        return ([ "ppe_cost":10, "duration":600, "range":"object", "effect":"sleep_food",
                  "desc":"Turns food or drink into a sleep potion (inert after 15 minutes). Whoever eats or drinks it sleeps 10 minutes per caster level. Standard save." ]);
    /* guidespells3-20261211: the two entries once thought missing; guide 6925 (Fingers of the Wind, level 3) and
       7223 (Swim as a Fish (Superior), level 5). */
    case "fingers of the wind":
        return ([ "ppe_cost":5, "duration":0, "range":"object", "effect":"fingers_wind",
                  "desc":"A conjured wind taps, bumps or presses a person or object, puts out a light, or knocks over a small loose object. 90 ft." ]);
    case "swim as a fish superior":
        return ([ "ppe_cost":12, "duration":600, "range":"touch", "effect":"swim_superior",
                  "desc":"Breathe underwater and swim expertly (98%) with no fatigue. Self or another by touch. 10 minutes per level." ]);
    case "mute":
        /* combatfeel-20261210 (owner 2026-12-10): guide Mute, level 9: P.P.E. 50 (6527, 7666), range 30 ft (one
           target in the room), duration 20 melees per level of the caster (300 s per level), standard save. */
        return ([ "ppe_cost":50, "duration":300, "range":"single",
                  "effect":"mute",
                  "desc":"Silences one target's voice: no speech and no spell incantations. 20 melees per caster level. Standard save negates." ]);
    case "magic net":
        return ([ "ppe_cost":7, "duration":120, "range":"single",
                  "effect":"net",
                  "desc":"Snares target in a magic net (30 MDC). Cannot flee but can fight. Save vs magic (14+) negates." ]);
    case "chameleon":
        return ([ "ppe_cost":6, "duration":600, "range":"self",
                  "effect":"chameleon",
                  "desc":"Camouflage self. +20% prowl for 10 minutes." ]);
    case "fear":
        return ([ "ppe_cost":5, "duration":60, "range":"single",
                  "effect":"fear",
                  "desc":"Frightens target. Save vs magic (12+) negates." ]);
    case "see aura":
        return ([ "ppe_cost":6, "duration":120, "range":"self",
                  "effect":"see_aura",
                  "desc":"See auras and alignments in the room for 2 minutes." ]); /* guide1-20261201: reference guide cost (line 6542) */
    case "impervious to fire":
        return ([ "ppe_cost":5, "duration":120, "range":"self",
                  "effect":"impervious_fire",
                  "desc":"Immune to fire and heat for 2 minutes." ]); /* guide1-20261201: reference guide cost (line 6603) */
    case "impervious to cold":
        return ([ "ppe_cost":12, "duration":120, "range":"self",
                  "effect":"impervious_cold",
                  "desc":"Immune to cold and ice for 2 minutes." ]);
    case "breath of life":
        return ([ "ppe_cost":10, "duration":0, "range":"touch",
                  "effect":"breath_of_life",
                  "desc":"Revive unconscious ally for 2d6 HP or SDC." ]);
    case "exorcism":
        return ([ "ppe_cost":30, "duration":0, "range":"single",
                  "effect":"exorcism",
                  "desc":"Banish spirits or harm undead. Save vs magic." ]); /* guide1-20261201: reference guide cost (line 6559) */
    case "heavy darkness":
        return ([ "ppe_cost":6, "duration":300, "range":"room",
                  "effect":"heavy_darkness",
                  "desc":"Magical darkness fills the room for 5 minutes." ]);
    case "words of truth":
        return ([ "ppe_cost":15, "duration":120, "range":"single",
                  "effect":"words_truth",
                  "desc":"Target cannot lie for 2 minutes." ]); /* guide1-20261201: reference guide cost (line 6627) */
    case "see invisible":
        return ([ "ppe_cost":4, "duration":120, "range":"self",
                  "effect":"see_invisible_spell",
                  "desc":"See invisible beings for 2 minutes." ]);
    case "animate dead":
        return ([ "ppe_cost":12, "duration":0, "range":"room",
                  "effect":"animate_dead",
                  "desc":"Raise one mindless undead servant from a corpse." ]);
    case "constrain being":
        return ([ "ppe_cost":20, "duration":60, "range":"single",
                  "effect":"constrain_being",
                  "desc":"Magically bind target. Cannot flee. Save vs magic (14+)." ]); /* guide1-20261201: reference guide cost (line 6590) */
    case "astral projection":
        return ([ "ppe_cost":10, "duration":120, "range":"self",
                  "effect":"astral_projection",
                  "desc":"Project your spirit. Body stays behind for 2 minutes." ]); /* guide1-20261201: reference guide cost (line 6547) */
    case "detect concealment":
        return ([ "ppe_cost":6, "duration":0, "range":"room",
                  "effect":"detect_concealment",
                  "desc":"Reveal invisible or camouflaged beings in the room." ]);
    case "mend wounds":
        return ([ "ppe_cost":8, "duration":0, "range":"touch",
                  "effect":"mend_wounds",
                  "desc":"Heal 2d6 HP or SDC on a living target." ]);
    case "sense danger":
        return ([ "ppe_cost":4, "duration":300, "range":"self",
                  "effect":"sense_danger",
                  "desc":"Danger sense warns of ambush for 5 minutes." ]);
    case "mystic alarm":
        return ([ "ppe_cost":5, "duration":3600, "range":"room",
                  "effect":"mystic_alarm",
                  "desc":"Magical alarm triggers if intruders enter the room." ]); /* guide1-20261201: reference guide cost (line 6529) */
    case "slow movement":
        return ([ "ppe_cost":8, "duration":60, "range":"single",
                  "effect":"slow_movement",
                  "desc":"Target moves at half speed. Save vs magic (14+)." ]);
    case "detect poison":
        return ([ "ppe_cost":4, "duration":0, "range":"touch",
                  "effect":"detect_poison",
                  "desc":"Detect poison or toxin in a target or object." ]);
    case "death trance":
        return ([ "ppe_cost":1, "duration":600, "range":"self",
                  "effect":"death_trance",
                  "desc":"Appear dead to casual inspection for 10 minutes." ]); /* guide1-20261201: reference guide cost (line 6596) */
    case "globe of silence":
        return ([ "ppe_cost":20, "duration":120, "range":"room",
                  "effect":"globe_silence",
                  "desc":"Magical silence fills the room for 2 minutes." ]); /* guide1-20261201: reference guide cost (line 6565) */
    case "burn":
        return ([ "ppe_cost":5, "duration":0, "range":"single",
                  "effect":"burn",
                  "desc":"Small flame scorches one target for 2d4 damage." ]);
    case "cure disorders":
        return ([ "ppe_cost":10, "duration":0, "range":"touch",
                  "effect":"cure_disorders",
                  "desc":"Remove fear, domination, and minor mental afflictions." ]);
    case "charismatic aura":
        return ([ "ppe_cost":10, "duration":300, "range":"self",
                  "effect":"charismatic_aura",
                  "desc":"+2 to MA-based social rolls for 5 minutes." ]); /* guide1-20261201: reference guide cost (line 6554) */
    case "repel animals":
        return ([ "ppe_cost":7, "duration":300, "range":"room",
                  "effect":"repel_animals",
                  "desc":"Animals flee the room for 5 minutes." ]); /* guide1-20261201: reference guide cost (line 6537) */
    case "cleanse":
        return ([ "ppe_cost":8, "duration":0, "range":"touch",
                  "effect":"cleanse",
                  "desc":"Remove poison, disease, and minor curses from a target." ]);
    case "luck curse":
        return ([ "ppe_cost":40, "duration":300, "range":"single",
                  "effect":"luck_curse",
                  "desc":"Curse target with bad luck for 5 minutes." ]); /* guide1-20261201: reference guide cost (line 6608) */
    case "wall of light":
        return ([ "ppe_cost":12, "duration":120, "range":"room",
                  "effect":"wall_of_light",
                  "desc":"Brilliant light fills the room, hindering evil beings." ]);
    case "wisps of confusion":
        return ([ "ppe_cost":40, "duration":60, "range":"single",
                  "effect":"wisps_confusion",
                  "desc":"Swirling lights confuse target. Save vs magic." ]); /* guide1-20261201: reference guide cost (line 6627) */

    /* ── Level 2 spells ────────────────────────────────────────────────────── */
    case "fire ball":
        return ([ "ppe_cost":10, "duration":0, "range":"single",
                  "effect":"fireball",
                  "desc":"4d6 MDC fire damage. No save." ]);
    case "carpet of adhesion":
        return ([ "ppe_cost":10, "duration":120, "range":"room",
                  "effect":"adhesion",
                  "desc":"Floor becomes sticky. Save vs magic or stuck. -2 APM while trapped." ]);
    case "invisibility simple":
        return ([ "ppe_cost":6, "duration":180, "range":"self",
                  "effect":"invisible",
                  "desc":"Caster invisible. Broken by combat or loud action." ]);

    /* ── Level 3 spells ────────────────────────────────────────────────────── */
    case "tongues":
        return ([ "ppe_cost":12, "duration":300, "range":"touch",
                  "effect":"tongues",
                  "desc":"Target understands and speaks all languages for 5 min per level." ]); /* guide1-20261201: reference guide cost (line 6620) */
    case "fire bolt":
        return ([ "ppe_cost":7, "duration":0, "range":"single",
                  "effect":"firebolt",
                  "desc":"5d6 MDC fire. Superior fire damage spell." ]);
    case "armor of ithan":
        return ([ "ppe_cost":10, "duration":300, "range":"self",
                  "effect":"ithan_armor",
                  "desc":"30 MDC magical field protects the caster for 5 minutes." ]);
    case "circle of flame":
        return ([ "ppe_cost":10, "duration":120, "range":"room",
                  "effect":"flame_circle",
                  "desc":"Ring of fire around caster. 2d6 MDC per round to anyone entering." ]); /* guide1-20261201: reference guide cost (line 6554) */
    case "telekinesis":
        return ([ "ppe_cost":6, "duration":120, "range":"room",
                  "effect":"spell_tk",
                  "desc":"Move objects with mind. Lift PS 20 equivalent. 2 minutes." ]); /* guide1-20261201: reference guide cost (line 6583) */

    /* ── Level 4 spells ────────────────────────────────────────────────────────── */
    case "energy field":
        return ([ "ppe_cost":10, "duration":120, "range":"self",
                  "effect":"energy_field",
                  "desc":"Invisible 100 MDC force barrier surrounds caster for 2 minutes." ]);
    case "ignite fire":
        return ([ "ppe_cost":6, "duration":0, "range":"room",
                  "effect":"ignite_fire",
                  "desc":"Instantly ignite any flammable material within 60 feet." ]);
    case "multiple image":
        return ([ "ppe_cost":7, "duration":240, "range":"self",
                  "effect":"multiple_image",
                  "desc":"1d4+1 illusory duplicates confuse attackers for 4 minutes." ]);
    case "shadow meld":
        return ([ "ppe_cost":10, "duration":120, "range":"self",
                  "effect":"shadow_meld",
                  "desc":"Merge with shadows in dim light. Near-invisible for 2 minutes." ]); /* guide1-20261201: reference guide cost (line 6573) */
    case "mask of deceit":
        return ([ "ppe_cost":15, "duration":600, "range":"self",
                  "effect":"mask_deceit",
                  "desc":"Appear as any specific person for 10 minutes." ]);

    /* ── Level 5 spells ────────────────────────────────────────────────────────── */
    case "domination":
        return ([ "ppe_cost":10, "duration":60, "range":"single",
                  "effect":"domination",
                  "desc":"Completely control one target for 1 minute. Save 16 ME negates." ]);
    case "escape":
        return ([ "ppe_cost":8, "duration":0, "range":"self",
                  "effect":"escape_spell",
                  "desc":"Instantly teleport 60 feet to an adjacent area." ]);
    case "fly":
        return ([ "ppe_cost":15, "duration":300, "range":"self",
                  "effect":"fly_spell",
                  "desc":"Fly at 50 mph for 5 minutes." ]);
    case "horrific illusion":
        return ([ "ppe_cost":10, "duration":240, "range":"single",
                  "effect":"horrific_illusion",
                  "desc":"Target sees terrifying vision. Save 14 ME or flee in panic." ]); /* guide1-20261201: reference guide cost (line 6568) */
    case "impervious to energy":
        return ([ "ppe_cost":20, "duration":120, "range":"self",
                  "effect":"impervious_energy",
                  "desc":"Immune to energy attacks for 2 minutes." ]);
    case "metamorphosis animal":
        return ([ "ppe_cost":25, "duration":600, "range":"self",
                  "effect":"metamorphosis",
                  "desc":"Transform into any animal up to twice caster's size for 10 minutes." ]); /* guide1-20261201: reference guide cost (line 6524) */

    /* ── Level 6 spells ────────────────────────────────────────────────────────── */
    case "call lightning":
        return ([ "ppe_cost":15, "duration":0, "range":"single",
                  "effect":"call_lightning",
                  "desc":"1d6x10 MDC lightning. Requires outdoor/open sky." ]);
    case "freeze":
        return ([ "ppe_cost":20, "duration":60, "range":"single",
                  "effect":"freeze_spell",
                  "desc":"2d6 MDC cold damage and entomb in ice. Save 16 PE avoids freeze." ]);
    case "negate mechanics":
        return ([ "ppe_cost":20, "duration":60, "range":"single",
                  "effect":"negate_mechanics",
                  "desc":"Disable one machine or vehicle for 1 minute." ]);
    case "restoration":
        return ([ "ppe_cost":750, "duration":0, "range":"touch",
                  "effect":"restoration_spell",
                  "desc":"Powerful healing: 2d6 HP/SDC or caster-level MDC." ]); /* guide1-20261201: reference guide cost (line 6539) */
    case "shadow bolt":
        return ([ "ppe_cost":15, "duration":0, "range":"single",
                  "effect":"shadow_bolt",
                  "desc":"3d6 MDC bolt of shadow energy." ]);
    case "time slip":
        return ([ "ppe_cost":20, "duration":30, "range":"self",
                  "effect":"time_slip",
                  "desc":"Phase out of normal time. Impervious to physical attacks for 2 melee rounds." ]);

    /* ── Level 7 spells ────────────────────────────────────────────────────────── */
    case "cloud of fear":
        return ([ "ppe_cost":24, "duration":240, "range":"room",
                  "effect":"cloud_of_fear",
                  "desc":"Panic up to 2d4 targets in room. Save 14 ME or flee screaming." ]);
    case "dispel magic barrier":
        return ([ "ppe_cost":20, "duration":0, "range":"single",
                  "effect":"dispel_barrier",
                  "desc":"Permanently remove one magic field, ward, or barrier." ]);
    case "invincible armor":
        return ([ "ppe_cost":25, "duration":300, "range":"self",
                  "effect":"invincible_armor",
                  "desc":"200 MDC magical force armor for 5 minutes." ]);
    case "mystic portal":
        return ([ "ppe_cost":60, "duration":120, "range":"touch",
                  "effect":"mystic_portal",
                  "desc":"Open doorway between two points up to 1 mile per level for 2 minutes." ]);
    case "protection circle simple":
        return ([ "ppe_cost":45, "duration":600, "range":"self",
                  "effect":"protection_circle",
                  "desc":"Supernatural beings cannot enter 10-foot circle for 10 minutes." ]); /* guide1-20261201: reference guide cost (line 6534) */

    /* ── Level 8 spells ────────────────────────────────────────────────────────── */
    case "energy drain":
        return ([ "ppe_cost":50, "duration":0, "range":"touch",
                  "effect":"energy_drain",
                  "desc":"Drain 2d6 PPE from target and absorb it. Save 15 PE negates." ]);
    case "eyes of thoth":
        return ([ "ppe_cost":8, "duration":3600, "range":"self",
                  "effect":"eyes_of_thoth",
                  "desc":"Read any language, alien script, or magical text for 1 hour." ]);
    case "locate":
        return ([ "ppe_cost":30, "duration":0, "range":"self",
                  "effect":"locate_spell",
                  "desc":"Locate a specific known person in the same region." ]);
    case "mass confusion":
        return ([ "ppe_cost":30, "duration":240, "range":"room",
                  "effect":"mass_confusion",
                  "desc":"Confuse all in area. Save 15 IQ or wander aimlessly for 4 minutes." ]);
    case "negate magic":
        return ([ "ppe_cost":30, "duration":0, "range":"single",
                  "effect":"negate_magic",
                  "desc":"Cancel one active spell or magic effect on a target." ]);
    case "rift walk":
        return ([ "ppe_cost":80, "duration":0, "range":"self",
                  "effect":"rift_walk",
                  "desc":"Step through ley line rift to any known location. Requires nearby ley line." ]);

    /* ── Level 9 spells ────────────────────────────────────────────────────────── */
    case "metamorphosis superior":
        return ([ "ppe_cost":100, "duration":600, "range":"self",
                  "effect":"meta_superior",
                  "desc":"Transform into any living creature up to 10x caster size. Retains psionics. 10 min/level." ]); /* guide1-20261201: reference guide cost (line 6523) */
    case "create zombie":
        return ([ "ppe_cost":250, "duration":0, "range":"touch",
                  "effect":"create_zombie",
                  "desc":"Animate a corpse as a mindless zombie servant. Limit: 1 per 2 levels." ]); /* guide1-20261201: reference guide cost (line 6592) */
    case "amulet":
        return ([ "ppe_cost":290, "duration":31536000, "range":"touch",
                  "effect":"amulet_spell",
                  "desc":"Enchant an object with a protective property. +2 to saves. Lasts 1 year." ]); /* guide1-20261201: reference guide cost (line 6545) */
    case "summon fog":
        return ([ "ppe_cost":140, "duration":600, "range":"room",
                  "effect":"summon_fog",
                  "desc":"Thick magical fog, zero visibility beyond 6 feet. 10 min/level." ]); /* guide1-20261201: reference guide cost (line 6576) */
    case "teleport":
        return ([ "ppe_cost":40, "duration":0, "range":"self",
                  "effect":"teleport_spell",
                  "desc":"Teleport to recall point. 10% failure at level 1, -1% per level (min 1%)." ]);
    case "energy disruption":
        return ([ "ppe_cost":12, "duration":0, "range":"room",
                  "effect":"energy_disruption",
                  "desc":"Disrupt all electronic/energy systems in area for 1d6 melees." ]); /* guide1-20261201: reference guide cost (line 6601) */

    /* ── Level 10 spells ────────────────────────────────────────────────────────── */
    case "life drain":
        return ([ "ppe_cost":25, "duration":0, "range":"touch",
                  "effect":"life_drain",
                  "desc":"Drain 4d6 HP from target. Caster gains half as HP. Save 16 PE negates." ]); /* guide1-20261201: reference guide cost (line 6606) */
    case "circle of protection superior":
        return ([ "ppe_cost":65, "duration":1800, "range":"self",
                  "effect":"circle_superior",
                  "desc":"Complete 20-foot barrier. No supernatural entity enters/exits. Blocks outside magic. 30 min/level." ]);
    case "create magic scroll":
        return ([ "ppe_cost":100, "duration":0, "range":"touch",
                  "effect":"create_scroll",
                  "desc":"Encode a known spell into parchment for one-time use by any character." ]); /* guide1-20261201: reference guide cost (line 6594) */
    case "fly as eagle":
        return ([ "ppe_cost":25, "duration":1800, "range":"self",
                  "effect":"fly_eagle",
                  "desc":"Fly at 100 mph with eagle maneuverability. Can target self or one other. 30 min/level." ]);
    case "turn dead superior":
        return ([ "ppe_cost":20, "duration":0, "range":"room",
                  "effect":"turn_dead_sup",
                  "desc":"Destroy up to 1d6 per level undead outright. Powerful undead save at 14." ]);
    case "impervious to magic energy":
        return ([ "ppe_cost":30, "duration":120, "range":"self",
                  "effect":"impervious_mdce",
                  "desc":"Immune to magical energy attacks and MDC energy weapons. 2 min/level." ]);

    /* ── Level 11 spells ────────────────────────────────────────────────────────── */
    case "dimensional envelope":
        return ([ "ppe_cost":80, "duration":86400, "range":"touch",
                  "effect":"dim_envelope",
                  "desc":"Create pocket dimension inside an object. 30 cu ft/level capacity. 24 hours/level." ]);
    case "soul drain":
        return ([ "ppe_cost":60, "duration":0, "range":"single",
                  "effect":"soul_drain",
                  "desc":"Drain 1d6 ME from target. Drained ME returns at 1/day. Save 18 ME negates." ]);
    case "mystic fulcrum":
        return ([ "ppe_cost":35, "duration":240, "range":"self",
                  "effect":"mystic_fulcrum",
                  "desc":"Double all spell ranges and damage. PPE cost for subsequent spells doubled. 4 min/level." ]);
    case "animate object":
        return ([ "ppe_cost":30, "duration":300, "range":"room",
                  "effect":"animate_object",
                  "desc":"Animate one object. PS 20, 50 SDC. Follows simple commands. 5 min/level." ]);
    case "anti magic cloud":
        return ([ "ppe_cost":140, "duration":600, "range":"room",
                  "effect":"anti_magic_cloud",
                  "desc":"No magic of any kind works in cloud. Affects caster. 10 min/level." ]);

    /* ── Level 12 spells ────────────────────────────────────────────────────────── */
    case "rift dimensional pocket":
        return ([ "ppe_cost":100, "duration":600, "range":"self",
                  "effect":"rift_dim_pocket",
                  "desc":"Step into pocket rift. Invisible and intangible. Can observe but not interact. 10 min/level." ]);
    case "resurrection":
        return ([ "ppe_cost":500, "duration":0, "range":"touch",
                  "effect":"resurrection_spell",
                  "desc":"Restore full life to recently dead (within 24 hours). Costs caster 2d6 PE permanently." ]);
    case "ressurection":
        return ([ "ppe_cost":500, "duration":0, "range":"touch",
                  "effect":"resurrection_spell",
                  "desc":"Restore full life to recently dead (within 24 hours). Costs caster 2d6 PE permanently." ]);
    case "create rift":
        return ([ "ppe_cost":200, "duration":0, "range":"touch",
                  "effect":"create_rift",
                  "desc":"Open a dimensional rift. Requires ley line proximity. Can transport unwilling target (save 18 PE)." ]);
    case "time hole":
        return ([ "ppe_cost":210, "duration":0, "range":"single",
                  "effect":"time_hole",
                  "desc":"Target falls into temporal bubble, frozen 1d4 melees. Save 18 PE negates." ]); /* guide1-20261201: reference guide cost (line 6618) */

    /* ── Level 13 spells ────────────────────────────────────────────────────────── */
    case "close rift":
        return ([ "ppe_cost":300, "duration":0, "range":"300ft",
                  "effect":"close_rift",
                  "desc":"Seal an open rift permanently. Prevents dimensional bleed. Caster must be level 13+." ]);
    case "create golem":
        return ([ "ppe_cost":500, "duration":0, "range":"touch",
                  "effect":"create_golem",
                  "desc":"Animate a golem from stone or metal. MDC 200, PS 40 supernatural, AR 16, APM 3. One max." ]);
    case "calling":
        return ([ "ppe_cost":8, "duration":0, "range":"dimensional",
                  "effect":"calling_spell",
                  "desc":"Call a named supernatural being across dimensions. Save 14 ME or compelled to appear." ]); /* guide1-20261201: reference guide cost (line 6552) */
    case "dimensional lock":
        return ([ "ppe_cost":200, "duration":86400, "range":"60ft radius",
                  "effect":"dim_lock",
                  "desc":"No dimensional travel, rifts, or teleportation in area. 24 hours per level." ]);
    case "re animation":
        return ([ "ppe_cost":250, "duration":0, "range":"touch",
                  "effect":"re_animation",
                  "desc":"Raise skeleton warrior from bones. MDC 60, AR 10, two attacks, 2d6 bone weapon." ]);

    /* ── Level 14 spells ────────────────────────────────────────────────────────── */
    case "power word kill":
        return ([ "ppe_cost":250, "duration":0, "range":"30ft",
                  "effect":"power_word_kill",
                  "desc":"Instantly kill one target level 6 or lower (save 18 ME). Higher levels: 4d6x10 MDC instead." ]);
    case "create magic weapon":
        return ([ "ppe_cost":400, "duration":0, "range":"touch",
                  "effect":"create_magic_weapon",
                  "desc":"Permanently enchant a weapon. +2 strike, +2d6 MDC, counts as MDC weapon. Glows faintly." ]);
    case "conjure elemental":
        return ([ "ppe_cost":350, "duration":300, "range":"self",
                  "effect":"conjure_elemental",
                  "desc":"Summon a minor elemental (fire/water/earth/air). MDC 150, 4d6 MDC attack, AR 14. 5 min/level." ]);
    case "seal rift":
        return ([ "ppe_cost":400, "duration":0, "range":"100ft",
                  "effect":"seal_rift",
                  "desc":"Permanently seal a nexus point, preventing all future rift formation there. Caster 14+." ]);

    /* ── Level 15 spells ────────────────────────────────────────────────────────── */
    case "wish":
        return ([ "ppe_cost":1000, "duration":0, "range":"unlimited",
                  "effect":"wish_spell",
                  "desc":"Alter reality in a limited but significant way. Scope is admin discretion. Wish is logged." ]);
    case "time warp age":
        return ([ "ppe_cost":500, "duration":0, "range":"60ft",
                  "effect":"time_warp_age",
                  "desc":"Age target 10 years per caster level. Humans past natural lifespan die. Save 20 ME." ]);
    case "rift to oblivion":
        return ([ "ppe_cost":700, "duration":0, "range":"30ft",
                  "effect":"rift_to_oblivion",
                  "desc":"Micro-rift under target. Save 20 PE or transported to random dimension. Success: 6d6 MDC." ]);
    case "supreme being summoning":
        return ([ "ppe_cost":2000, "duration":600, "range":"self",
                  "effect":"supreme_being",
                  "desc":"Summon a god-like entity for one task. Lose 1d4x10 max PPE permanently. Nexus required." ]);

    default:
        return 0;
    }
}

/* ── Save vs magic ─────────────────────────────────────────────────────────── */
/* Returns 1 if target successfully saves. */

private int save_check(object target) {
    int me;
    int bonus;
    int roll;

    me = (int)target->query_stats("ME");
    if(me >= 26)      bonus = 3;
    else if(me >= 21) bonus = 2;
    else if(me >= 17) bonus = 1;
    else              bonus = 0;
    roll = random(20) + 1 + bonus;
    return (roll >= 15);
}

/* combatfeel-20261210 (guide 6502): the standard save vs spell magic. 1D20 plus the target's M.E. bonus (as
   save_check) and any tattoo save bonus, against 12 for a caster of level 1 to 3, 13 for 4 to 7, 14 for 8 to 11,
   15 for 12 and up. */
private int standard_save(object caster, object target) {
    int lvl, need, me, bonus;

    /* godcast-20261210 (owner 2026-12-10): nothing resists a godling's spells */
    if(caster && lower_case("" + (string)caster->query_race()) == "godling") return 0;

    lvl = caster ? (int)caster->query_level() : 1;
    if(lvl >= 12)     need = 15;
    else if(lvl >= 8) need = 14;
    else if(lvl >= 4) need = 13;
    else              need = 12;
    me = (int)target->query_stats("ME");
    if(me >= 26)      bonus = 3;
    else if(me >= 21) bonus = 2;
    else if(me >= 17) bonus = 1;
    else              bonus = 0;
    bonus += to_int("" + (string)target->getenv("tattoo_save_magic_bonus"));
    return random(20) + 1 + bonus >= need;
}

/* ── Individual effect handlers ────────────────────────────────────────────── */

private void fx_globe(object target) {
    object room;
    room = environment(this_player());
    if(!room) return;
    room->set_property("light", 5);
    write("A brilliant globe of daylight springs into being, illuminating the area.\n");
    say(this_player()->query_cap_name() + " summons a globe of daylight.");
    call_out("end_globe", 240, room);
}

void end_globe(object room) {
    if(!objectp(room)) return;
    room->set_property("light", 2);
    tell_room(room, "The globe of daylight fades.\n");
}

private void fx_sense_evil(object target) {
    object *contents;
    int i;
    int found;
    string names;

    contents = all_inventory(environment(this_player()));
    found = 0;
    names = "";
    for(i = 0; i < sizeof(contents); i++) {
        if(contents[i] == this_player()) continue;
        if(!living(contents[i])) continue;
        if((int)contents[i]->query_alignment() < -200) {
            found++;
            names += (string)contents[i]->query_short() + " ";
        }
    }
    if(found > 0)
        write("Your magical senses tingle.  You detect evil: " + names + "\n");
    else
        write("You sense no evil in the immediate area.\n");
}

private void fx_sense_magic(object target) {
    object *contents;
    int i;
    int found;
    string names;

    contents = all_inventory(environment(this_player()));
    found = 0;
    names = "";
    for(i = 0; i < sizeof(contents); i++) {
        if(contents[i] == this_player()) continue;
        if((int)contents[i]->query_stats("max_PPE") > 0) {
            found++;
            names += (string)contents[i]->query_short() + " ";
        } else if((int)contents[i]->query_property("magical")) {
            found++;
            names += (string)contents[i]->query_short() + " ";
        }
    }
    if(found > 0)
        write("Your magical senses tingle.  You detect magic: " + names + "\n");
    else
        write("You sense no magic in the immediate area.\n");
}

private void fx_stun(object target) {
    object *contents;
    int i;
    int stunned;

    write("You clap your hands and unleash a thunderous boom!\n");
    say(this_player()->query_cap_name() + " unleashes a deafening thunderclap!");
    contents = all_inventory(environment(this_player()));
    stunned = 0;
    for(i = 0; i < sizeof(contents); i++) {
        if(!living(contents[i])) continue;
        if(contents[i] == this_player()) continue;
        if(member_array(this_player(), (object *)contents[i]->query_attackers()) == -1)
            continue;
        if(save_check(contents[i])) {
            tell_object(contents[i], "You resist the thunderclap!\n");
            continue;
        }
        contents[i]->set_property("stunned", 1);
        tell_object(contents[i],
            "You are stunned by the thunderclap and cannot act!\n");
        call_out("end_stun", 15, contents[i]);
        stunned++;
    }
    if(stunned > 0)
        write(stunned + " enemy/enemies stunned.\n");
    else
        write("No enemies were stunned.\n");
}

void end_stun(object who) {
    if(!objectp(who)) return;
    who->set_property("stunned", 0);
    tell_object(who, "You recover from the stun.\n");
}

private void fx_damage(object target) {
    int level;
    int damage;
    int i;
    int cur_mdc;
    int cur_sdc;

    if(!target) {
        write("Cast at whom?  Syntax: cast energy bolt at <target>\n");
        return;
    }
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    damage = 0;
    for(i = 0; i < level; i++)
        damage += random(6) + 1;

    write("You hurl a bolt of magical energy!  " + damage + " MDC!\n");
    tell_object(target,
        this_player()->query_cap_name() + " hurls a bolt of magical energy at you!\n");
    say(this_player()->query_cap_name() + " hurls a bolt of energy at " +
        target->query_cap_name() + "!");

    /* MDC damage: bypass armor, hit MDC pool directly (magic ignores physical armor) */
    if((int)RIFTS_D->is_rifts_race((string)target->query_race())) {
        /* MD on a Rifts being: the MDC pool of an MDC being, x MD_TO_SDC on S.D.C. then HP of any other (mdsdc-20261130) */
        RIFTS_COMBAT_D->apply_md_to_body(target, damage, "You are destroyed by magical energy!\n");
    } else {
        /* Non-Rifts target: hit HP */
        cur_sdc = (int)target->query_hp();
        cur_sdc -= damage;
        if(cur_sdc < 0) {
            target->set_hp(0);
            catch(target->die());
        } else {
            target->set_hp(cur_sdc);
        }
    }
}

private void fx_heal(object target) {
    int hp_roll;
    int sdc_roll;
    int cur_hp;
    int max_hp;
    int cur_sdc;
    int max_sdc;

    if(!target) target = this_player();
    hp_roll  = random(6) + random(6) + 2;   /* 2d6 */
    sdc_roll = random(8) + 1;                /* 1d8 */

    cur_hp  = (int)target->query_stats("rifts_hp");
    max_hp  = (int)target->query_stats("max_rifts_hp");
    cur_sdc = (int)target->query_stats("SDC");
    max_sdc = (int)target->query_stats("max_SDC");

    if(max_sdc > 0 && cur_sdc < max_sdc) {
        int new_sdc;
        new_sdc = cur_sdc + sdc_roll;
        if(new_sdc > max_sdc) new_sdc = max_sdc;
        target->set_stats("SDC", new_sdc);
        write("You channel healing energy.  " + sdc_roll + " SDC restored.\n");
    } else {
        int new_hp;
        new_hp = cur_hp + hp_roll;
        if(new_hp > max_hp) new_hp = max_hp;
        target->set_stats("rifts_hp", new_hp);
        write("You channel healing energy.  " + hp_roll + " HP restored.\n");
    }
    if(target != this_player())
        tell_object(target, this_player()->query_cap_name() + " heals your wounds.\n");
}

private void fx_mark(object target) {
    if(!target) {
        write("Cast at whom?  Syntax: cast light target at <target>\n");
        return;
    }
    target->set_property("magically_lit", 1);
    write(target->query_cap_name() + " is surrounded by magical light!\n");
    tell_object(target, "You are marked by magical light and cannot hide!\n");
    say(this_player()->query_cap_name() + " marks " + target->query_cap_name() +
        " with magical light!");
    call_out("end_mark", 180, target);
}

void end_mark(object who) {
    if(!objectp(who)) return;
    who->set_property("magically_lit", 0);
    tell_object(who, "The magical light fades from you.\n");
}

private void fx_pocket(object target) {
    write("You weave a dimensional pocket into existence around yourself.\n"
          "Extradimensional storage is active for one week.\n"
          "Use 'store <item>' and 'retrieve <item>' while the pocket is open.\n");
    this_player()->setenv("has_dim_pocket", "1");
    this_player()->set_property("dim_pocket_until", time() + 604800);
}

private void fx_familiar(object target) {
    object fam;
    object room;

    room = environment(this_player());
    if(this_player()->query_property("has_familiar")) {
        write("You already have a familiar bonded.\n");
        return;
    }
    fam = new("/std/obj/rifts_familiar");
    if(!fam) {
        write("The summoning fails.\n");
        return;
    }
    if(room) fam->move(room);
    catch(fam->bind_to(this_player()));
    this_player()->set_property("has_familiar", 1);
    write("A small magical familiar materializes and bonds to your spirit.\n");
    say((string)this_player()->query_cap_name() + " summons a familiar!");
}

/* godcast-20261210 (owner 2026-12-10): windrush with no target blasts the whole room; with a target, only that one.
   windall-20261210 (owner 2026-12-10): the room is every living in it but the caster, players included, fighting
   or not; each one the blast lands on (its P.E. save fails) is thrown. A godling caster is never resisted. No numbers
   in the text (owner 2026-12-10). */
private void windrush_one(object target, int sure) {
    object room, dest_room;
    string *exits;
    string dest, tname;
    int idx, pe_save, impact_dmg;

    tname = (string)target->query_cap_name();
    room  = environment(this_player());

    /* PE save vs difficulty 14 to resist */
    pe_save = random(20) + 1;
    pe_save += ((int)target->query_stats("PE") > 10)
               ? ((int)target->query_stats("PE") - 10) : 0;
    /* creatures flagged can_be_windrush are always blown away, no PE save; nor does anyone resist a godling */
    if((int)target->query_property("can_be_windrush") || sure) pe_save = 0;

    exits = (string *)room->query_exits();
    if(!exits || sizeof(exits) < 1) {
        /* no exits: slam into wall */
        impact_dmg = random(6) + random(6) + 2;
        write(tname + " slams into the wall!\n");
        tell_object(target, "A wall of wind slams into you! You crash against the wall!\n");
        say(tname + " slams into the wall from the magical gust!", ({ this_player(), target }));
        if((int)target->query_sdc() > 0) target->add_sdc(-impact_dmg);
        else target->add_hp(-impact_dmg);
        return;
    }

    if(pe_save >= 14) {
        write(tname + " staggers but resists your wind blast!\n");
        tell_object(target,
            "A wall of wind slams into you - you stagger but hold your ground!\n");
        say(tname + " staggers but resists the wind blast!", ({ this_player(), target }));
        return;
    }

    idx  = random(sizeof(exits));
    dest = (string)room->query_exit(exits[idx]);

    write("You hurl " + tname + " away on a blast of wind, toward the " + exits[idx] + "!\n");
    tell_object(target, "A wall of wind slams into you and hurls you across the room!\n");
    say(tname + " is hurled away " + exits[idx] + " on the wind!", ({ this_player(), target }));

    if(objectp(target) && stringp(dest)) {
        target->cease_all_attacks();
        target->move(dest);
        dest_room = environment(target);
        if(dest_room)
            tell_room(dest_room, tname + " tumbles in, thrown by magical wind.\n", ({ target }));
    }

    /* 1d6 SDC impact on landing */
    impact_dmg = random(6) + 1;
    if(!objectp(target)) return;
    if((int)target->query_sdc() > 0) target->add_sdc(-impact_dmg);
    else target->add_hp(-impact_dmg);
}

private void fx_windrush(object target) {
    object me, *inv, *hit;
    int i, sure;

    me = this_player();
    sure = lower_case("" + (string)me->query_race()) == "godling";
    if(target) {
        if(!living(target) || environment(target) != environment(me)) { write("You don't see them here.\n"); return; }
        write("A blast of magical wind erupts from your hands!\n");
        say((string)me->query_cap_name() + " hurls a blast of magical wind at " +
            (string)target->query_cap_name() + "!", ({ me, target }));
        windrush_one(target, sure);
        return;
    }
    inv = all_inventory(environment(me));
    hit = ({});
    for(i = 0; i < sizeof(inv); i++) {
        if(!inv[i] || inv[i] == me || !living(inv[i])) continue;
        hit += ({ inv[i] });
    }
    write("A howling blast of magical wind erupts from your hands and sweeps the room!\n");
    say((string)me->query_cap_name() + " unleashes a howling blast of wind across the room!", ({ me }));
    if(!sizeof(hit)) { write("The wind howls through, but there is no one here to blow away.\n"); return; }
    for(i = 0; i < sizeof(hit); i++)
        if(objectp(hit[i]) && environment(hit[i]) == environment(me)) windrush_one(hit[i], sure);
}

private void fx_swimasafish(object target) {
    int duration;
    int level;
    string tname;

    if(!target) target = this_player();
    level    = (int)this_player()->query_level();
    duration = 600 * level;
    tname    = (string)target->query_cap_name();

    target->set_property("swim_as_fish_active",  1);
    target->set_property("swim_as_fish_expires",  time() + duration);

    tell_object(target,
        "Gills briefly form along your neck. You feel at home in water.\n");
    if(environment(target)) {
        say(tname + " shimmers briefly as water-breathing magic takes hold.",
            ({ target }));
    }
    call_out("end_swimasafish", duration, target);
}

void end_swimasafish(object who) {
    if(!objectp(who)) return;
    who->set_property("swim_as_fish_active", 0);
    who->set_property("swim_as_fish_expires", 0);
    tell_object(who, "Your aquatic adaptation fades.\n");
}

private void fx_tongues(object target) {
    int duration;
    int level;
    string tname;

    if(!target) target = this_player();
    level    = (int)this_player()->query_level();
    duration = 300 * level;
    tname    = (string)target->query_cap_name();

    target->set_property("tongues_active",  1);
    target->set_property("tongues_expires", time() + duration);

    tell_object(target,
        "Your tongue and mind open to all languages. "
        "You could speak to anyone right now.\n");
    if(target != this_player()) {
        tell_object(this_player(),
            tname + " glows faintly as the tongues spell takes hold.\n");
    }
    if(environment(target))
        say(tname + " glows faintly as a tongues spell takes hold.",
            ({ target, this_player() }));
    call_out("end_tongues", duration, target);
}

void end_tongues(object who) {
    if(!objectp(who)) return;
    who->set_property("tongues_active",  0);
    who->set_property("tongues_expires", 0);
    tell_object(who, "The gift of tongues fades from your mind.\n");
}

/* ── New Level 1-3 spell handlers ──────────────────────────────────────────── */

private void fx_smoke(object target) {
    object room;
    room = environment(this_player());
    if(!room) return;
    room->set_property("smoke_filled", 1);
    write("Thick clouds of smoke billow from your hands, filling the area!\n");
    say(this_player()->query_cap_name() +
        " fills the room with billowing clouds of magical smoke!");
    call_out("end_smoke", 120, room);
}

void end_smoke(object room) {
    if(!objectp(room)) return;
    room->set_property("smoke_filled", 0);
    tell_room(room, "The magical smoke dissipates.\n");
}

private void fx_blind(object target) {
    int dur;
    if(!target) {
        write("Cast at whom?  Syntax: cast blinding flash at <target>\n");
        return;
    }
    dur = random(4) + 1;
    target->set_property("blinded", 1);
    write("A burst of blinding light erupts in " + (string)target->query_cap_name() +
          "'s face!\n");
    tell_object(target,
        "A blinding flash of light sears your eyes! You cannot see!\n");
    say(this_player()->query_cap_name() + " unleashes a blinding flash!");
    call_out("end_blind", dur * 15, target);
}

void end_blind(object who) {
    if(!objectp(who)) return;
    who->set_property("blinded", 0);
    tell_object(who, "Your vision clears.\n");
}

private void fx_levitate(object target) {
    if((int)this_player()->query_property("levitating")) {
        write("You are already levitating.\n");
        return;
    }
    this_player()->set_property("levitating", 1);
    write("You rise gently off the ground, floating on magical force.\n");
    say(this_player()->query_cap_name() + " rises off the ground, levitating!");
    call_out("end_levitate", 180, this_player());
}

void end_levitate(object who) {
    if(!objectp(who)) return;
    who->set_property("levitating", 0);
    tell_object(who, "The levitation fades and you settle back to the ground.\n");
}

private object find_net_combat_target(object caster) {
    object *inv;
    object *atk;
    int i;

    if(!caster) return 0;
    atk = (object *)caster->query_attackers();
    if(atk && sizeof(atk)) return atk[0];
    inv = all_inventory(environment(caster));
    for(i = 0; i < sizeof(inv); i++) {
        if(!inv[i] || !living(inv[i]) || inv[i] == caster) continue;
        atk = (object *)inv[i]->query_attackers();
        if(atk && member_array(caster, atk) != -1) return inv[i];
    }
    return 0;
}

private void fx_net(object target) {
    object caster;
    object net;
    int me_save;

    caster = this_player();
    if(!target)
        target = find_net_combat_target(caster);
    if(!target) {
        write("Cast at whom?  Syntax: cast magic net at <target>\n"
              "Or: magicnet <target>\n");
        return;
    }
    if(!living(target) || environment(target) != environment(caster)) {
        write("You don't see them here.\n");
        return;
    }
    if(target->query_property("magic_net_obj")) {
        write("They are already caught in a magic net!\n");
        return;
    }
    if(lower_case((string)caster->query_race()) != "godling") {
        me_save = (int)target->query_stats("ME") + random(20) + 1;
        if(me_save >= 14) {
            tell_object(target, "Glowing strands reach for you but you resist!\n");
            write((string)target->query_cap_name() + " resists the magic net!\n");
            return;
        }
    }
    net = new("/std/obj/magic_net");
    if(!net) {
        write("The spell fizzles.\n");
        return;
    }
    net->move(environment(target));
    net->capture(target, caster);
}

/* ── guidespells1-20261210 (owner 2026-12-10, Q12): eight guide spells of levels 2 to 5 ─────────────────────────
   Combat penalties and bonuses go into the target's "spell_mods" property, read by daemon/rifts_combat.c spell_mod().
   Durations are per caster level. Nothing here is saved over logout. */

/* The worn M.D.C. body armor the guide says blind, paralysis and trance cannot get through. */
private int in_mdc_armor(object who) {
    object *inv;
    int i;

    if(!who) return 0;
    inv = all_inventory(who);
    for(i = 0; i < sizeof(inv); i++)
        if(inv[i] && (int)inv[i]->query_property("mdc_armor") && inv[i]->query_worn() == who &&
           (int)RIFTS_COMBAT_D->is_body_armor(inv[i]) && !(int)RIFTS_COMBAT_D->armor_is_broken(inv[i]))
            return 1;
    return 0;
}

private int caster_level() {
    int lvl;

    lvl = (int)this_player()->query_level();
    return lvl < 1 ? 1 : lvl;
}

/* A one-target spell: the target in the room, or a message and 0. */
private object spell_target(object target, string name) {
    object caster;

    caster = this_player();
    if(!target || target == caster) {
        write(capitalize(name) + " at whom?  Syntax: cast " + name + " at <target>\n");
        return 0;
    }
    if(!living(target) || environment(target) != environment(caster)) {
        write("You don't see them here.\n");
        return 0;
    }
    return target;
}

private void add_spell_mod(object who, string key, int st, int pa, int dg, int half, int dur) {
    mapping m;

    m = (mapping)who->query_property("spell_mods");
    if(!mapp(m)) m = ([]);
    m[key] = ({ st, pa, dg, half, time() + dur });
    who->set_property("spell_mods", m);
    call_out("end_spell_mod", dur, who, key);
}

int has_spell_mod(object who, string key) {
    mapping m;

    if(!who) return 0;
    m = (mapping)who->query_property("spell_mods");
    return mapp(m) && pointerp(m[key]) && m[key][4] > time();
}

void end_spell_mod(object who, string key) {
    mapping m;
    string msg;

    if(!objectp(who)) return;
    m = (mapping)who->query_property("spell_mods");
    if(!mapp(m) || !pointerp(m[key])) return;
    if(m[key][4] > time()) return;            /* cast again since: the later call ends it */
    map_delete(m, key);
    who->set_property("spell_mods", m);
    switch(key) {
    case "befuddle":         msg = "Your head clears."; break;
    case "heavy_breathing":  msg = "The dreadful breathing fades away."; break;
    case "float_air":        msg = "You settle gently back to the ground."; break;
    case "blind":            msg = "Your sight returns."; break;
    case "superhuman_speed": msg = "Your body slows to its normal speed."; break;
    case "paralysis_lesser":
        msg = "Feeling returns to your leg.";
        if(!who->query_property("magic_net_obj")) who->remove_property("cannot_move");
        break;
    default: msg = 0;
    }
    if(msg) tell_object(who, msg + "\n");
}

/* Guide Befuddle (6829): -2 strike, parry and dodge, attacks per melee halved; skills -20% is not built. */
private void fx_befuddle(object target) {
    if(!(target = spell_target(target, "befuddle"))) return;
    if(standard_save(this_player(), target)) {
        write((string)target->query_cap_name() + " shakes off your befuddlement.\n");
        tell_object(target, "A wave of confusion washes over you and passes.\n");
        return;
    }
    add_spell_mod(target, "befuddle", -2, -2, -2, 1, 120 * caster_level());
    write((string)target->query_cap_name() + " looks confused and disoriented.\n");
    tell_object(target, "Your thoughts scatter. You feel confused and slow.\n");
    tell_room(environment(target), (string)target->query_cap_name() + " looks confused.\n", ({ this_player(), target }));
}

/* Guide Heavy Breathing (6876): 60% flee in terror; the rest are -2 to strike and -1 to parry and dodge. */
private void fx_heavy_breathing(object target) {
    if(!(target = spell_target(target, "heavy breathing"))) return;
    write("A slow, heavy breathing rises out of nowhere around " + (string)target->query_cap_name() + ".\n");
    tell_object(target, "Heavy, labored breathing sounds right beside you, but nothing is there.\n");
    if(standard_save(this_player(), target)) {
        tell_object(target, "You steady your nerves.\n");
        write((string)target->query_cap_name() + " is not frightened.\n");
        return;
    }
    if(random(100) < 60) {
        tell_object(target, "You panic and flee in terror!\n");
        tell_room(environment(target), (string)target->query_cap_name() + " panics and flees!\n", ({ target }));
        target->cease_all_attacks();
        target->run_away();
        return;
    }
    add_spell_mod(target, "heavy_breathing", -2, -1, -1, 0, 75 * caster_level());
    tell_object(target, "You shake in your boots.\n");
    write((string)target->query_cap_name() + " trembles with fear.\n");
}

/* Guide Float in Air (6931): -1 to strike, parry and dodge while floating; half speed is not built. */
private void fx_float_air(object target) {
    if(!target) target = this_player();
    if(!living(target) || environment(target) != environment(this_player())) { write("You don't see them here.\n"); return; }
    add_spell_mod(target, "float_air", -1, -1, -1, 0, 150 * caster_level());
    if(target == this_player()) write("Air currents lift you a foot off the ground.\n");
    else {
        write("Air currents lift " + (string)target->query_cap_name() + " a foot off the ground.\n");
        tell_object(target, "Air currents lift you a foot off the ground.\n");
    }
    tell_room(environment(target), (string)target->query_cap_name() + " floats up off the ground.\n", ({ this_player(), target }));
}

/* Guide Paralysis: Lesser (6980), the leg: speed nearly gone (cannot walk away), -2 to parry and dodge. */
private void fx_paralysis_lesser(object target) {
    if(!(target = spell_target(target, "paralysis lesser"))) return;
    if(in_mdc_armor(target)) {
        write("Your spell cannot reach " + (string)target->query_cap_name() + " through that armor.\n");
        return;
    }
    if(standard_save(this_player(), target)) {
        write((string)target->query_cap_name() + " resists the paralysis.\n");
        tell_object(target, "A numbness grips your leg for a moment, then passes.\n");
        return;
    }
    add_spell_mod(target, "paralysis_lesser", 0, -2, -2, 0, 60 * caster_level());
    target->set_property("cannot_move", 1);
    write((string)target->query_cap_name() + "'s leg goes rigid.\n");
    tell_object(target, "Your leg goes numb and will not move!\n");
    tell_room(environment(target), (string)target->query_cap_name() + " staggers on a rigid leg.\n", ({ this_player(), target }));
}

/* Guide Resist Fire (6987): fire, normal and mystic, does half damage (index 6538: 6 P.P.E.). */
private void fx_resist_fire(object target) {
    int dur;

    if(!target) target = this_player();
    if(!living(target) || environment(target) != environment(this_player())) { write("You don't see them here.\n"); return; }
    dur = 300 * caster_level();
    target->set_property("resist_fire", time() + dur);
    call_out("end_resist_fire", dur, target);
    if(target == this_player()) write("A cool shimmer settles over your skin.\n");
    else {
        write("A cool shimmer settles over " + (string)target->query_cap_name() + ".\n");
        tell_object(target, "A cool shimmer settles over your skin.\n");
    }
}

void end_resist_fire(object who) {
    if(!objectp(who) || (int)who->query_property("resist_fire") > time()) return;
    who->remove_property("resist_fire");
    tell_object(who, "The cool shimmer fades from your skin.\n");
}

/* Half damage while Resist Fire runs (fire bolt, fire ball, burn). */
private int fire_resisted(object target, int damage) {
    if(!target || (int)target->query_property("resist_fire") <= time()) return damage;
    tell_object(target, "Your resistance blunts the flames.\n");
    return damage > 1 ? damage / 2 : 1;
}

/* Guide Blind (7024): -5 to strike, -10 to parry and dodge; misdirected spells and falling are not built. */
private void fx_blind_spell(object target) {
    if(!(target = spell_target(target, "blind"))) return;
    if(in_mdc_armor(target)) {
        write("Your spell cannot reach " + (string)target->query_cap_name() + " through that armor.\n");
        return;
    }
    if(standard_save(this_player(), target)) {
        write((string)target->query_cap_name() + " blinks and resists your spell.\n");
        tell_object(target, "Your vision dims for a moment, then clears.\n");
        return;
    }
    add_spell_mod(target, "blind", -5, -10, -10, 0, 60 * caster_level());
    write((string)target->query_cap_name() + " is struck blind!\n");
    tell_object(target, "Darkness swallows your sight. You are blind!\n");
    tell_room(environment(target), (string)target->query_cap_name() + " gropes about, blinded.\n", ({ this_player(), target }));
}

/* Guide Trance (7126): a hypnotic daze; the target cannot act or fight. Following simple orders is not built. */
private void fx_trance(object target) {
    int dur;

    if(!(target = spell_target(target, "trance"))) return;
    if(in_mdc_armor(target)) {
        write("Your spell cannot reach " + (string)target->query_cap_name() + " through that armor.\n");
        return;
    }
    if(standard_save(this_player(), target)) {
        write((string)target->query_cap_name() + " resists the trance.\n");
        tell_object(target, "Your eyes grow heavy for a moment, then you shake it off.\n");
        return;
    }
    dur = 300 * caster_level();
    target->cease_all_attacks();
    target->set_paralyzed(dur, "You stand in a hypnotic daze and can do nothing.");
    write((string)target->query_cap_name() + " falls into a hypnotic daze.\n");
    tell_room(environment(target), (string)target->query_cap_name() + " stares blankly into nothing.\n", ({ this_player(), target }));
}

/* Guide Superhuman Speed (Superhuman Strength's neighbour): +2 to parry and +6 to dodge; the speed of 44 is not built. */
private void fx_superhuman_speed(object target) {
    if(!target) target = this_player();
    if(!living(target) || environment(target) != environment(this_player())) { write("You don't see them here.\n"); return; }
    add_spell_mod(target, "superhuman_speed", 0, 2, 6, 0, 60 * caster_level());
    if(target == this_player()) write("Your body surges with incredible speed.\n");
    else {
        write((string)target->query_cap_name() + " blurs with incredible speed.\n");
        tell_object(target, "Your body surges with incredible speed.\n");
    }
}

/* combatfeel-20261210: Mute. The target's "muted" property holds the time it ends; std/living.c refuses speech
   commands and cmds/mortal/_cast.c refuses spells while it lasts. */
private void fx_mute(object target) {
    object caster;
    int dur, lvl;

    caster = this_player();
    if(!target || target == caster) {
        write("Mute at whom?  Syntax: mute <target>\n");
        return;
    }
    if(!living(target) || environment(target) != environment(caster)) {
        write("You don't see them here.\n");
        return;
    }
    if((int)target->query_property("muted") > time()) {
        write((string)target->query_cap_name() + " is already mute.\n");
        return;
    }
    if(standard_save(caster, target)) {
        tell_object(target, "Your throat tightens for a moment, then the feeling passes.\n");
        write((string)target->query_cap_name() + " resists your spell of silence.\n");
        return;
    }
    lvl = (int)caster->query_level();
    if(lvl < 1) lvl = 1;
    dur = 300 * lvl;
    target->set_property("muted", time() + dur);
    write("You weave silence around " + (string)target->query_cap_name() + "'s throat. Not a sound escapes.\n");
    tell_object(target, "Your throat locks tight. You cannot make a sound!\n");
    tell_room(environment(caster), (string)caster->query_cap_name() + " gestures at " +
        (string)target->query_cap_name() + ", whose voice falls silent.\n", ({ caster, target }));
    call_out("end_mute", dur, target);
}

void end_mute(object who) {
    if(!objectp(who)) return;
    if((int)who->query_property("muted") > time()) return;   /* cast again since: that one ends it */
    who->remove_property("muted");
    tell_object(who, "Your voice returns.\n");
}

void end_net(object who) {
    object net;

    if(!objectp(who)) return;
    net = who->query_property("magic_net_obj");
    if(net && objectp(net)) {
        catch(net->release_victim(""));
        return;
    }
    who->remove_property("entangled");
    who->remove_property("cannot_move");
    tell_object(who, "The magical net dissolves. You can move freely again.\n");
}

private void fx_chameleon(object target) {
    this_player()->set_property("chameleon_active", 1);
    write("Your form shifts to match the surroundings.\n");
    call_out("end_chameleon", 600, this_player());
}

void end_chameleon(object who) {
    if(!objectp(who)) return;
    who->remove_property("chameleon_active");
    tell_object(who, "Your chameleon camouflage fades.\n");
}

private void fx_fear(object target) {
    if(!target) {
        write("Cast at whom?  Syntax: cast fear at <target>\n");
        return;
    }
    if((int)target->query_stats("ME") + random(20) + 1 >= 12) {
        write((string)target->query_cap_name() + " resists your fear spell!\n");
        return;
    }
    target->set_property("feared", 1);
    tell_object(target, "Terror grips you! You struggle to hold your ground.\n");
    call_out("end_fear", 60, target);
}

private void fx_see_aura(object target) {
    object *inv;
    int i;

    inv = all_inventory(environment(this_player()));
    write("Auras flicker into view:\n");
    for(i = 0; i < sizeof(inv); i++) {
        if(!inv[i] || !living(inv[i])) continue;
        write("  " + (string)inv[i]->query_cap_name() +
            " (alignment " + (string)inv[i]->query_alignment() + ")\n");
    }
    this_player()->set_property("see_aura_active", 1);
    call_out("end_see_aura", 120, this_player());
}

void end_see_aura(object who) {
    if(!objectp(who)) return;
    who->remove_property("see_aura_active");
    tell_object(who, "Your aura sight fades.\n");
}

private void fx_impervious_fire(object target) {
    if((int)this_player()->query_property("impervious_fire")) {
        write("You are already impervious to fire.\n");
        return;
    }
    this_player()->set_property("impervious_fire", 1);
    write("Flames cannot touch you for the next two minutes.\n");
    call_out("end_impervious_fire", 120, this_player());
}

void end_impervious_fire(object who) {
    if(!objectp(who)) return;
    who->remove_property("impervious_fire");
    tell_object(who, "Your fire immunity fades.\n");
}

private void fx_impervious_cold(object target) {
    if((int)this_player()->query_property("impervious_cold")) {
        write("You are already impervious to cold.\n");
        return;
    }
    this_player()->set_property("impervious_cold", 1);
    write("Cold cannot harm you for the next two minutes.\n");
    call_out("end_impervious_cold", 120, this_player());
}

void end_impervious_cold(object who) {
    if(!objectp(who)) return;
    who->remove_property("impervious_cold");
    tell_object(who, "Your cold immunity fades.\n");
}

private void fx_see_invisible_spell(object target) {
    if((int)this_player()->query_property("see_invisible_active")) {
        write("You already see the invisible.\n");
        return;
    }
    this_player()->set_property("see_invisible_active", 1);
    write("Hidden shapes shimmer into view for the next two minutes.\n");
    call_out("end_see_invisible_spell", 120, this_player());
}

void end_see_invisible_spell(object who) {
    if(!objectp(who)) return;
    who->remove_property("see_invisible_active");
    tell_object(who, "Your magical sight of the invisible fades.\n");
}

private void fx_animate_dead(object target) {
    int cur;

    cur = (int)this_player()->query_property("zombie_count");
    if(cur >= 1) {
        write("You already control an animated dead servant.\n");
        return;
    }
    this_player()->set_property("zombie_count", 1);
    write("Necromantic energy crawls into a nearby corpse. It lurches upright!\n"
          "A shambling servant awaits your orders.\n");
    say(this_player()->query_cap_name() + " animates a corpse!");
}

private void fx_constrain_being(object target) {
    int me_save;

    if(!target || !living(target)) {
        write("Constrain whom?  Syntax: cast constrain being at <target>\n");
        return;
    }
    if((int)target->query_property("entangled")) {
        write("They are already constrained.\n");
        return;
    }
    me_save = (int)target->query_stats("ME") + random(20) + 1;
    if(me_save >= 14) {
        write((string)target->query_cap_name() + " breaks free of the binding!\n");
        tell_object(target, "You shrug off a magical attempt to bind you.\n");
        return;
    }
    target->set_property("entangled", 1);
    write("Bands of force lock " + (string)target->query_cap_name() + " in place!\n");
    tell_object(target, "Magical bonds hold you fast! You cannot flee.\n");
    call_out("end_constrained_being", 60, target);
}

void end_constrained_being(object who) {
    if(!objectp(who)) return;
    who->remove_property("entangled");
    tell_object(who, "The magical bonds holding you dissolve.\n");
}

private void fx_astral_projection(object target) {
    if((int)this_player()->query_property("astral_active")) {
        write("You are already projecting astrally.\n");
        return;
    }
    this_player()->set_property("astral_active", 1);
    write("Your spirit rises from your body. You perceive the room from above.\n"
          "Your body remains behind, vulnerable, for two minutes.\n");
    say(this_player()->query_cap_name() +
        "'s eyes glaze over as their spirit departs the body.");
    call_out("end_astral_projection", 120, this_player());
}

void end_astral_projection(object who) {
    if(!objectp(who)) return;
    who->remove_property("astral_active");
    tell_object(who, "Your spirit snaps back into your body.\n");
    if(objectp(environment(who)))
        tell_room(environment(who),
            who->query_cap_name() + " blinks and returns fully to the flesh.\n",
            ({ who }));
}

private void fx_detect_concealment(object target) {
    object *inv, *items;
    int i, j;
    int found;

    inv = all_inventory(environment(this_player()));
    found = 0;
    write("You sweep the area for hidden presences:\n");
    for(i = 0; i < sizeof(inv); i++) {
        if(!inv[i] || !living(inv[i])) continue;
        if((int)inv[i]->query_property("invisible_spell") ||
           (int)inv[i]->query_property("chameleon_active")) {
            write("  You reveal " + (string)inv[i]->query_cap_name() +
                " concealed nearby.\n");
            found = 1;
        }
    }
    /* guidespells2-20261210: Detect Concealment negates any Concealment spell here, carried or lying about */
    for(i = 0; i < sizeof(inv); i++) {
        if(!inv[i]) continue;
        items = living(inv[i]) ? all_inventory(inv[i]) : ({ inv[i] });
        for(j = 0; j < sizeof(items); j++) {
            if(!items[j] || !items[j]->query_property("spell_concealed")) continue;
            items[j]->remove_property("spell_concealed");
            write("  You reveal " + obj_name(items[j]) + (living(inv[i]) && inv[i] != this_player() ?
                  ", carried by " + (string)inv[i]->query_cap_name() : "") + ".\n");
            found = 1;
        }
    }
    if(!found) write("  Nothing concealed detected.\n");
}

private void fx_mend_wounds(object target) {
    int heal;
    int cur;
    int mx;

    if(!target || !living(target)) {
        write("Mend whom?  Syntax: cast mend wounds at <target>\n");
        return;
    }
    heal = random(6) + 1 + random(6) + 1;
    /* defects-20261129 (owner approved 2026-11-29): capped as heal wounds is,
       rifts_hp at max_rifts_hp and S.D.C. at max_SDC when there is one. */
    cur = (int)target->query_stats("rifts_hp");
    if(cur > 0) {
        mx = (int)target->query_stats("max_rifts_hp");
        if(mx > 0 && cur + heal > mx) target->set_stats("rifts_hp", mx);
        else target->set_stats("rifts_hp", cur + heal);
        target->set_hp((int)target->query_hp() + heal);
    } else {
        cur = (int)target->query_stats("SDC");
        mx = (int)target->query_stats("max_SDC");
        if(mx > 0 && cur + heal > mx) target->set_stats("SDC", mx);
        else target->set_stats("SDC", cur + heal);
    }
    write("You mend " + (string)target->query_cap_name() +
        " for " + heal + " points.\n");
    tell_object(target, "Warm healing magic closes your wounds.\n");
}

private void fx_sense_danger(object target) {
    this_player()->set_property("sense_danger_active", 1);
    write("Your instincts sharpen. You sense danger for the next five minutes.\n");
    call_out("end_sense_danger", 300, this_player());
}

void end_sense_danger(object who) {
    if(!objectp(who)) return;
    who->remove_property("sense_danger_active");
    tell_object(who, "Your danger sense fades.\n");
}

private void fx_death_trance(object target) {
    this_player()->set_property("death_trance", 1);
    write("You slow your heartbeat and still your breath. You appear dead.\n");
    say(this_player()->query_cap_name() + " collapses, seemingly lifeless.");
    call_out("end_death_trance", 600, this_player());
}

void end_death_trance(object who) {
    if(!objectp(who)) return;
    who->remove_property("death_trance");
    tell_object(who, "The death trance ends. Life returns to your limbs.\n");
}

private void fx_globe_silence(object target) {
    object room;

    room = environment(this_player());
    if(!room) return;
    room->set_property("globe_silence", 1);
    write("You weave a globe of silence over the room.\n");
    say(this_player()->query_cap_name() + " gestures and sound seems to die.");
    call_out("end_globe_silence", 120, room);
}

void end_globe_silence(object room) {
    if(!objectp(room)) return;
    room->remove_property("globe_silence");
}

private void fx_burn(object target) {
    int damage;
    int i;
    int cur_mdc;
    int cur_hp;

    if(!target) {
        write("Cast at whom?  Syntax: cast burn at <target>\n");
        return;
    }
    if((int)target->query_property("impervious_fire")) {
        write("Your flames fail to harm " + (string)target->query_cap_name() + ".\n");
        return;
    }
    damage = 0;
    for(i = 0; i < 2; i++) damage += random(4) + 1;
    damage = fire_resisted(target, damage);   /* guidespells1-20261210 */
    write("You scorch " + (string)target->query_cap_name() + " for " + damage + "!\n");
    tell_object(target,
        this_player()->query_cap_name() + " lashes you with magical fire!\n");
    say(this_player()->query_cap_name() + " scorches " +
        (string)target->query_cap_name() + " with a burst of flame!");
    if((int)target->query_property("mdc_creature")) {
        cur_mdc = (int)target->query_stats("MDC");
        target->set_stats("MDC", cur_mdc - damage);
    } else {
        cur_hp = (int)target->query_stats("rifts_hp");
        if(cur_hp > 0)
            target->set_stats("rifts_hp", cur_hp - damage);
        else {
            cur_hp = (int)target->query_stats("SDC");
            target->set_stats("SDC", cur_hp - damage);
        }
    }
}

private void fx_cure_disorders(object target) {
    if(!target || !living(target)) {
        write("Cure whom?  Syntax: cast cure disorders at <target>\n");
        return;
    }
    target->remove_property("feared");
    target->remove_property("dominated");
    target->remove_property("slowed");
    target->remove_property("confused");
    write("You cleanse " + (string)target->query_cap_name() +
          " of minor mental afflictions.\n");
    tell_object(target, "A calming warmth clears your mind.\n");
}

private void fx_charismatic_aura(object target) {
    this_player()->set_property("charismatic_aura", 1);
    write("A magnetic aura surrounds you for five minutes.\n");
    call_out("end_charismatic_aura", 300, this_player());
}

void end_charismatic_aura(object who) {
    if(!objectp(who)) return;
    who->remove_property("charismatic_aura");
    tell_object(who, "Your charismatic aura fades.\n");
}

private void fx_repel_animals(object target) {
    object room;

    room = environment(this_player());
    if(!room) return;
    room->set_property("repel_animals", 1);
    write("You ward the room against natural animals.\n");
    call_out("end_repel_animals", 300, room);
}

void end_repel_animals(object room) {
    if(!objectp(room)) return;
    room->remove_property("repel_animals");
}

private void fx_cleanse(object target) {
    if(!target || !living(target)) {
        write("Cleanse whom?  Syntax: cast cleanse at <target>\n");
        return;
    }
    target->remove_property("poisoned");
    target->remove_property("diseased");
    target->remove_property("possessed");
    target->remove_property("cursed");
    write("You cleanse " + (string)target->query_cap_name() + ".\n");
    tell_object(target, "Purifying magic washes through you.\n");
}

private void fx_luck_curse(object target) {
    int me_save;

    if(!target || !living(target)) {
        write("Curse whom?  Syntax: cast luck curse at <target>\n");
        return;
    }
    me_save = (int)target->query_stats("ME");
    if(random(20) + 1 + me_save / 5 >= 14) {
        write((string)target->query_cap_name() + " resists your curse!\n");
        return;
    }
    target->set_property("luck_cursed", 1);
    write("You curse " + (string)target->query_cap_name() + " with ill fortune!\n");
    tell_object(target, "A cold weight settles on your luck.\n");
    call_out("end_luck_curse", 300, target);
}

void end_luck_curse(object who) {
    if(!objectp(who)) return;
    who->remove_property("luck_cursed");
    tell_object(who, "The curse on your luck fades.\n");
}

private void fx_wall_of_light(object target) {
    object room;

    room = environment(this_player());
    if(!room) return;
    room->set_property("wall_of_light", 1);
    write("Radiance floods the room!\n");
    say(this_player()->query_cap_name() + " fills the room with blinding holy light!");
    call_out("end_wall_of_light", 120, room);
}

void end_wall_of_light(object room) {
    if(!objectp(room)) return;
    room->remove_property("wall_of_light");
    tell_room(room, "The wall of light fades.\n");
}

private void fx_wisps_confusion(object target) {
    int me_save;

    if(!target || !living(target)) {
        write("Confuse whom?  Syntax: cast wisps of confusion at <target>\n");
        return;
    }
    me_save = (int)target->query_stats("ME");
    if(random(20) + 1 + me_save / 5 >= 15) {
        write((string)target->query_cap_name() + " shakes off the wisps!\n");
        return;
    }
    target->set_property("confused", 1);
    write("Swirling lights bewilder " + (string)target->query_cap_name() + "!\n");
    tell_object(target, "Dancing lights scramble your thoughts!\n");
    call_out("end_wisps_confusion", 60, target);
}

void end_wisps_confusion(object who) {
    if(!objectp(who)) return;
    who->remove_property("confused");
    tell_object(who, "Your mind clears.\n");
}

private void fx_mystic_alarm(object target) {
    object room;

    room = environment(this_player());
    if(!room) return;
    room->set_property("mystic_alarm", 1);
    room->set_property("mystic_alarm_caster", this_player());
    write("You ward the room with a silent mystic alarm.\n");
    say(this_player()->query_cap_name() + " murmurs a warding incantation.");
}

private void fx_slow_movement(object target) {
    int me_save;

    if(!target || !living(target)) {
        write("Slow whom?  Syntax: cast slow movement at <target>\n");
        return;
    }
    me_save = (int)target->query_stats("ME") + random(20) + 1;
    if(me_save >= 14) {
        write((string)target->query_cap_name() + " resists the slowing magic.\n");
        return;
    }
    target->set_property("slowed", 1);
    write("Magic drags at " + (string)target->query_cap_name() + "'s limbs.\n");
    tell_object(target, "Your movements feel heavy and sluggish!\n");
    call_out("end_slow_movement", 60, target);
}

void end_slow_movement(object who) {
    if(!objectp(who)) return;
    who->remove_property("slowed");
    tell_object(who, "The slowing magic wears off.\n");
}

private void fx_detect_poison(object target) {
    if(!target) {
        write("Detect poison on what?  Syntax: cast detect poison at <target>\n");
        return;
    }
    if((int)target->query_property("poisoned")) {
        write("You detect active poison in " + (string)target->query_short() + ".\n");
        return;
    }
    write("You detect no poison.\n");
}

private void fx_breath_of_life(object target) {
    int heal;
    int cur;

    if(!target || !living(target)) {
        write("Cast on whom?  Syntax: cast breath of life at <target>\n");
        return;
    }
    heal = random(6) + 1 + random(6) + 1;
    cur = (int)target->query_stats("rifts_hp");
    if(cur <= 0) {
        target->set_stats("rifts_hp", heal);
        target->set_hp(heal);
        write("Life returns to " + (string)target->query_cap_name() + "!\n");
        tell_object(target, "Warm life-force flows into you!\n");
        return;
    }
    cur = (int)target->query_stats("SDC");
    target->set_stats("SDC", cur + heal);
    write("You channel healing life-force into " +
        (string)target->query_cap_name() + ".\n");
}

private void fx_exorcism(object target) {
    int dmg;

    if(!target) {
        write("Cast at whom?  Syntax: cast exorcism at <target>\n");
        return;
    }
    if((int)target->query_property("undead") ||
       (string)target->query_race() == "secondary vampire" ||
       (string)target->query_race() == "wild vampire") {
        dmg = (random(6) + 1 + random(6) + 1) * 10;
        RIFTS_COMBAT_D->apply_power_damage(this_player(), target, dmg, 0);   /* mdweapons: S.D.C., own number */
        write("Holy power sears the undead!\n");
        return;
    }
    if((int)target->query_stats("ME") + random(20) + 1 >= 14) {
        write((string)target->query_cap_name() + " resists the exorcism.\n");
        return;
    }
    target->remove_property("possessed");
    write("You banish any possessing influence from " +
        (string)target->query_cap_name() + ".\n");
}

private void fx_heavy_darkness(object target) {
    object room;

    room = environment(this_player());
    if(!room) return;
    room->set_property("heavy_darkness", 1);
    room->set_property("light", 0);
    write("Magical darkness swallows the room.\n");
    say((string)this_player()->query_cap_name() +
        " plunges the room into heavy darkness!");
    call_out("end_heavy_darkness", 300, room);
}

void end_heavy_darkness(object room) {
    if(!objectp(room)) return;
    room->remove_property("heavy_darkness");
    if(!(int)room->query_property("light"))
        room->set_property("light", 1);
    tell_room(room, "The magical darkness lifts.\n", ({}));
}

private void fx_words_truth(object target) {
    if(!target || !living(target)) {
        write("Cast on whom?  Syntax: cast words of truth at <target>\n");
        return;
    }
    if((int)target->query_stats("ME") + random(20) + 1 >= 14) {
        write((string)target->query_cap_name() + " resists your compulsion.\n");
        return;
    }
    target->set_property("words_of_truth", 1);
    tell_object(target, "You feel compelled to speak only the truth.\n");
    call_out("end_words_truth", 120, target);
}

void end_words_truth(object who) {
    if(!objectp(who)) return;
    who->remove_property("words_of_truth");
    tell_object(who, "The compulsion to speak truth fades.\n");
}

private void fx_fireball(object target) {
    int damage;
    int i;
    int cur_mdc;
    int cur_hp;

    if(!target) {
        write("Cast at whom?  Syntax: cast fire ball at <target>\n");
        return;
    }
    if((int)target->query_property("impervious_fire")) {
        write("The fire ball washes over " + (string)target->query_cap_name() +
            " harmlessly.\n");
        tell_object(target, "Flames curl around you without effect.\n");
        return;
    }
    damage = 0;
    for(i = 0; i < 4; i++) damage += random(6) + 1;
    damage = fire_resisted(target, damage);   /* guidespells1-20261210 */
    write("A blazing ball of fire erupts from your hands! " + damage + " MDC!\n");
    tell_object(target,
        this_player()->query_cap_name() + " hurls a fire ball at you!\n");
    say(this_player()->query_cap_name() + " unleashes a fire ball at " +
        (string)target->query_cap_name() + "!");
    if((int)RIFTS_D->is_rifts_race((string)target->query_race())) {
        /* MD on a Rifts being: the MDC pool of an MDC being, x MD_TO_SDC on S.D.C. then HP of any other (mdsdc-20261130) */
        RIFTS_COMBAT_D->apply_md_to_body(target, damage, 0);
    } else {
        cur_hp = (int)target->query_hp() - damage;
        if(cur_hp < 0) { target->set_hp(0); catch(target->die()); }
        else target->set_hp(cur_hp);
    }
}

private void fx_adhesion(object target) {
    object *contents;
    int i;
    int stuck;
    object room;

    room = environment(this_player());
    if(!room) return;
    write("The floor becomes a sticky mass of magical adhesive!\n");
    say(this_player()->query_cap_name() + " coats the floor in magical adhesive!");
    room->set_property("adhesion_floor", 1);
    contents = all_inventory(room);
    stuck = 0;
    for(i = 0; i < sizeof(contents); i++) {
        if(!living(contents[i])) continue;
        if(contents[i] == this_player()) continue;
        if((int)contents[i]->query_stats("ME") + random(20) + 1 >= 14) {
            tell_object(contents[i], "You resist the carpet of adhesion!\n");
            continue;
        }
        contents[i]->set_property("stuck_adhesion", 1);
        tell_object(contents[i],
            "The floor holds your feet fast! You are stuck!\n");
        call_out("end_adhesion_one", 120, contents[i]);
        stuck++;
    }
    call_out("end_adhesion_room", 120, room);
    if(stuck > 0) write(stuck + " beings are stuck to the floor.\n");
}

void end_adhesion_one(object who) {
    if(!objectp(who)) return;
    who->set_property("stuck_adhesion", 0);
    tell_object(who, "You pull free from the adhesion.\n");
}

void end_adhesion_room(object room) {
    if(!objectp(room)) return;
    room->set_property("adhesion_floor", 0);
    tell_room(room, "The magical adhesive dissolves from the floor.\n");
}

private void fx_invisible(object target) {
    if((int)this_player()->query_property("invisible_spell")) {
        write("You are already invisible.\n");
        return;
    }
    this_player()->set_property("invisible_spell", 1);
    write("You fade from sight completely.\n");
    say(this_player()->query_cap_name() + " shimmers and vanishes!");
    call_out("end_invisible", 180, this_player());
}

void end_invisible(object who) {
    if(!objectp(who)) return;
    who->set_property("invisible_spell", 0);
    tell_object(who, "Your invisibility fades.\n");
    tell_room(environment(who),
        who->query_cap_name() + " shimmers back into visibility.\n",
        ({ who }));
}

private void fx_firebolt(object target) {
    int damage;
    int i;
    int cur_mdc;
    int cur_hp;

    if(!target) {
        write("Cast at whom?  Syntax: cast fire bolt at <target>\n");
        return;
    }
    if((int)target->query_property("impervious_fire")) {
        write("Your fire bolt fails to harm " + (string)target->query_cap_name() + ".\n");
        tell_object(target, "Flames curl around you without effect.\n");
        return;
    }
    damage = 0;
    for(i = 0; i < 5; i++) damage += random(6) + 1;
    damage = fire_resisted(target, damage);   /* guidespells1-20261210 */
    write("A lance of fire streaks from your hand! " + damage + " MDC!\n");
    tell_object(target,
        this_player()->query_cap_name() + " hurls a fire bolt at you!\n");
    say(this_player()->query_cap_name() + " hurls a fire bolt at " +
        (string)target->query_cap_name() + "!");
    if((int)RIFTS_D->is_rifts_race((string)target->query_race())) {
        /* MD on a Rifts being: the MDC pool of an MDC being, x MD_TO_SDC on S.D.C. then HP of any other (mdsdc-20261130) */
        RIFTS_COMBAT_D->apply_md_to_body(target, damage, 0);
    } else {
        cur_hp = (int)target->query_hp() - damage;
        if(cur_hp < 0) { target->set_hp(0); catch(target->die()); }
        else target->set_hp(cur_hp);
    }
}

private void fx_ithan_armor(object target) {
    int cur_mdc;
    if((int)this_player()->query_property("ithan_armor")) {
        write("You already have an Armor of Ithan field.\n");
        return;
    }
    this_player()->set_property("ithan_armor", 30);
    /* Temporary protective pool (works for MDC and SDC casters; never
       changes MDC/SDC/HP stats; static, so it cannot outlive logout). */
    RIFTS_COMBAT_D->add_armor_field(this_player(), "spell:ithan", 30, 300,
        "Armor of Ithan");
    write("A glowing magical field surrounds you: +30 MDC!\n");
    say(this_player()->query_cap_name() + " is surrounded by a shimmering magical field!");
    call_out("end_ithan_armor", 300, this_player());
}

void end_ithan_armor(object who) {
    int mdc_val;
    int armor_val;
    if(!objectp(who)) return;
    if(!(int)who->query_property("ithan_armor")) return;
    who->set_property("ithan_armor", 0);
    RIFTS_COMBAT_D->remove_armor_field(who, "spell:ithan");
    tell_object(who, "Your Armor of Ithan field dissipates.\n");
}

private void fx_flame_circle(object target) {
    object room;
    room = environment(this_player());
    if(!room) return;
    room->set_property("flame_circle", 1);
    write("A ring of magical fire erupts around you!\n");
    say(this_player()->query_cap_name() + " is ringed by magical flame!");
    call_out("end_flame_circle", 120, room);
}

void end_flame_circle(object room) {
    if(!objectp(room)) return;
    if(fire_fed(room)) { call_out("end_flame_circle", 120, room); return; }   /* guidespells2: Fuel Flame */
    room->set_property("flame_circle", 0);
    tell_room(room, "The circle of flame dies down.\n");
}

private void fx_spell_tk(object target) {
    string target_name;
    if(!target) {
        write("Move what?  Syntax: cast telekinesis at <target>\n");
        return;
    }
    target_name = (string)target->query_name();
    if(!target_name) target_name = "object";
    if(living(target)) {
        write("You push " + (string)target->query_cap_name() +
              " with telekinetic force!\n");
        tell_object(target,
            this_player()->query_cap_name() +
            " pushes you with invisible telekinetic force!\n");
        say(this_player()->query_cap_name() +
            " pushes " + (string)target->query_cap_name() + " telekinetically!");
    } else {
        write("You lift " + target_name + " with your mind and set it nearby.\n");
        say(this_player()->query_cap_name() + " levitates " + target_name +
            " telekinetically.");
    }
}

/* ── Level 4-8 spell handlers ──────────────────────────────────────────────── */

private void fx_energy_field(object target) {
    int cur_mdc;
    if((int)this_player()->query_property("energy_field_active")) {
        write("Your energy field is already active.\n");
        return;
    }
    this_player()->set_property("energy_field_active", 100);
    RIFTS_COMBAT_D->add_armor_field(this_player(), "spell:energy_field", 100,
        120, "energy field");
    write("An invisible force barrier crackles to life around you: +100 MDC!\n");
    say(this_player()->query_cap_name() + " is shielded by an invisible energy field!");
    call_out("end_energy_field", 120, this_player());
}

void end_energy_field(object who) {
    int mdc_val;
    int field_val;
    if(!objectp(who)) return;
    if(!(int)who->query_property("energy_field_active")) return;
    who->set_property("energy_field_active", 0);
    RIFTS_COMBAT_D->remove_armor_field(who, "spell:energy_field");
    tell_object(who, "Your energy field dissipates.\n");
}

private void fx_ignite_fire(object target) {
    object room;
    room = environment(this_player());
    if(!room) return;
    write("You concentrate and a burst of magical flame ignites nearby materials!\n");
    say(this_player()->query_cap_name() + " ignites a burst of magical fire!");
    room->set_property("fire_ignited", 1);
    call_out("end_ignite_fire", 60, room);
}

void end_ignite_fire(object room) {
    if(!objectp(room)) return;
    if(fire_fed(room)) { call_out("end_ignite_fire", 60, room); return; }   /* guidespells2: Fuel Flame */
    room->set_property("fire_ignited", 0);
    tell_room(room, "The magical flames flicker out.\n");
}

private void fx_multiple_image(object target) {
    int copies;
    if((int)this_player()->query_property("mirror_images")) {
        write("Your images are already active.\n");
        return;
    }
    copies = random(4) + 2;
    this_player()->set_property("mirror_images", copies);
    write("You split into " + copies + " identical copies! Attackers must guess the real you.\n");
    say(this_player()->query_cap_name() + " multiplies into " + copies + " identical images!");
    call_out("end_mirror_images", 240, this_player());
}

void end_mirror_images(object who) {
    if(!objectp(who)) return;
    who->set_property("mirror_images", 0);
    tell_object(who, "Your mirror images fade.\n");
    tell_room(environment(who), who->query_cap_name() + "'s illusions vanish.\n", ({ who }));
}

private void fx_shadow_meld(object target) {
    object room;
    int light;
    room = environment(this_player());
    if(!room) return;
    light = (int)room->query_property("light");
    if(light > 3) {
        write("There are no shadows to meld into here. You need dim light or darkness.\n");
        return;
    }
    if((int)this_player()->query_property("shadow_melded")) {
        write("You are already merged with the shadows.\n");
        return;
    }
    this_player()->set_property("shadow_melded", 1);
    write("You flow into the shadows, becoming nearly invisible in the dimness.\n");
    say(this_player()->query_cap_name() + " merges with the shadows!");
    call_out("end_shadow_meld", 120, this_player());
}

void end_shadow_meld(object who) {
    if(!objectp(who)) return;
    who->set_property("shadow_melded", 0);
    tell_object(who, "You emerge from the shadows.\n");
}

private void fx_mask_deceit(object target) {
    if((int)this_player()->query_property("mask_of_deceit")) {
        write("You are already wearing a mask of deceit.\n");
        return;
    }
    this_player()->set_property("mask_of_deceit", 1);
    write("Your face shimmers and reshapes into different features. Your voice changes to match.\n");
    say(this_player()->query_cap_name() + "'s features shift and blur...");
    call_out("end_mask_deceit", 600, this_player());
}

void end_mask_deceit(object who) {
    if(!objectp(who)) return;
    who->set_property("mask_of_deceit", 0);
    tell_object(who, "The mask of deceit fades. Your true face returns.\n");
}

private void fx_domination(object target) {
    int me;
    int roll;
    if(!target) {
        write("Dominate whom?  Syntax: cast domination at <target>\n");
        return;
    }
    if(!living(target)) {
        write("Domination only works on living beings.\n");
        return;
    }
    me   = (int)target->query_stats("ME");
    roll = random(20) + 1 + (me >= 26 ? 3 : me >= 21 ? 2 : me >= 17 ? 1 : 0);
    if(roll >= 16) {
        tell_object(target, "A crushing mental force washes over you, but you resist!\n");
        write(target->query_cap_name() + " resists your domination!\n");
        return;
    }
    target->set_property("dominated", 1);
    write("Your will crushes " + (string)target->query_cap_name() + "! They obey your commands!\n");
    tell_object(target, this_player()->query_cap_name() + "'s will overwhelms your mind!\n");
    say(this_player()->query_cap_name() + " dominates " + (string)target->query_cap_name() + "!");
    call_out("end_domination", 60, target);
}

void end_domination(object who) {
    if(!objectp(who)) return;
    who->set_property("dominated", 0);
    tell_object(who, "The magical compulsion fades. Your will is your own again.\n");
}

private void fx_escape_spell(object target) {
    object room;
    string *exits;
    string dest;
    int idx;
    room  = environment(this_player());
    if(!room) return;
    exits = (string *)room->query_exits();
    if(!exits || sizeof(exits) < 1) {
        write("There is nowhere to teleport to.\n");
        return;
    }
    idx  = random(sizeof(exits));
    dest = (string)room->query_exit(exits[idx]);
    write("Reality tears around you and you vanish!\n");
    say(this_player()->query_cap_name() + " vanishes in a flash of magical energy!");
    this_player()->stop_fight();
    if(stringp(dest)) {
        this_player()->move(dest);
        write("You materialize 60 feet away, safe from immediate danger.\n");
    }
}

private void fx_fly_spell(object target) {
    if((int)this_player()->query_property("flying_magic")) {
        write("You are already flying by magical means.\n");
        return;
    }
    this_player()->set_property("flying_magic", 1);
    write("You rise from the ground on magical force. You can fly at 50 mph!\n");
    say(this_player()->query_cap_name() + " rises into the air on magical wings!");
    call_out("end_fly_spell", 300, this_player());
}

void end_fly_spell(object who) {
    if(!objectp(who)) return;
    who->set_property("flying_magic", 0);
    tell_object(who, "Your magical flight ends. You descend to the ground.\n");
}

private void fx_horrific_illusion(object target) {
    int me;
    int roll;
    if(!target) {
        write("Cast at whom?  Syntax: cast horrific illusion at <target>\n");
        return;
    }
    if(!living(target)) {
        write("Horrific illusion only works on living beings.\n");
        return;
    }
    me   = (int)target->query_stats("ME");
    roll = random(20) + 1 + (me >= 26 ? 3 : me >= 21 ? 2 : me >= 17 ? 1 : 0);
    if(roll >= 14) {
        tell_object(target, "Terrible visions grip you for a moment, but you see through the illusion!\n");
        write(target->query_cap_name() + " resists the horrific illusion!\n");
        return;
    }
    target->set_property("terrified", 1);
    target->stop_fight();
    write("The illusion strikes " + (string)target->query_cap_name() + " with absolute horror!\n");
    tell_object(target, "Nightmarish visions overwhelm you! You must flee!\n");
    say(this_player()->query_cap_name() + " drives " + (string)target->query_cap_name() + " into blind panic!");
    call_out("end_horrific_illusion", 240, target);
}

void end_horrific_illusion(object who) {
    if(!objectp(who)) return;
    who->set_property("terrified", 0);
    tell_object(who, "The horrific visions fade from your mind.\n");
}

private void fx_impervious_energy(object target) {
    if((int)this_player()->query_property("impervious_energy")) {
        write("You are already impervious to energy attacks.\n");
        return;
    }
    this_player()->set_property("impervious_energy", 1);
    write("A magical field envelops you. Lasers, plasma, and electricity cannot harm you!\n");
    say(this_player()->query_cap_name() + " becomes impervious to energy attacks!");
    call_out("end_impervious_energy", 120, this_player());
}

void end_impervious_energy(object who) {
    if(!objectp(who)) return;
    who->set_property("impervious_energy", 0);
    tell_object(who, "Your energy immunity fades.\n");
}

private void fx_metamorphosis(object target) {
    if((int)this_player()->query_property("metamorphed")) {
        write("You are already in animal form.\n");
        return;
    }
    this_player()->set_property("metamorphed", 1);
    write("Your body flows and reshapes. You transform into an animal form!\n");
    say(this_player()->query_cap_name() + " transforms into an animal!");
    call_out("end_metamorphosis", 600, this_player());
}

void end_metamorphosis(object who) {
    if(!objectp(who)) return;
    who->set_property("metamorphed", 0);
    tell_object(who, "You flow back to your natural form.\n");
    tell_room(environment(who), who->query_cap_name() + " returns to normal form.\n", ({ who }));
}

private void fx_call_lightning(object target) {
    int damage;
    int cur_mdc;
    int cur_hp;
    object room;
    if(!target) {
        write("Call lightning at whom?  Syntax: cast call lightning at <target>\n");
        return;
    }
    room = environment(this_player());
    if(room && !(int)room->query_property("outdoors") &&
       !(int)room->query_property("open_sky")) {
        write("There is no open sky above. Call lightning requires outdoor conditions.\n");
        return;
    }
    damage = (random(6) + 1) * 10;
    write("Storm clouds gather! A bolt of lightning crashes down! " + damage + " MDC!\n");
    tell_object(target, this_player()->query_cap_name() + " calls lightning down upon you!\n");
    say(this_player()->query_cap_name() + " summons a bolt of lightning!");
    if((int)RIFTS_D->is_rifts_race((string)target->query_race())) {
        /* MD on a Rifts being: the MDC pool of an MDC being, x MD_TO_SDC on S.D.C. then HP of any other (mdsdc-20261130) */
        RIFTS_COMBAT_D->apply_md_to_body(target, damage, 0);
    } else {
        cur_hp = (int)target->query_hp() - damage;
        if(cur_hp < 0) { target->set_hp(0); catch(target->die()); }
        else target->set_hp(cur_hp);
    }
}

private void fx_freeze_spell(object target) {
    int damage;
    int i;
    int cur_mdc;
    int cur_hp;
    int pe;
    int roll;
    if(!target) {
        write("Freeze whom?  Syntax: cast freeze at <target>\n");
        return;
    }
    if((int)target->query_property("impervious_cold")) {
        write("The cold fails to harm " + (string)target->query_cap_name() + ".\n");
        tell_object(target, "Ice and frost slide off you without effect.\n");
        return;
    }
    damage = 0;
    for(i = 0; i < 2; i++) damage += random(6) + 1;
    write("A wave of intense cold sweeps over " + (string)target->query_cap_name() +
          "! " + damage + " MDC!\n");
    tell_object(target, this_player()->query_cap_name() + " encases you in ice!\n");
    say(this_player()->query_cap_name() + " freezes " + (string)target->query_cap_name() + " solid!");
    if((int)RIFTS_D->is_rifts_race((string)target->query_race())) {
        /* MD on a Rifts being: the MDC pool of an MDC being, x MD_TO_SDC on S.D.C. then HP of any other (mdsdc-20261130) */
        RIFTS_COMBAT_D->apply_md_to_body(target, damage, 0);
    } else {
        cur_hp = (int)target->query_hp() - damage;
        if(cur_hp < 0) { target->set_hp(0); catch(target->die()); }
        else target->set_hp(cur_hp);
    }
    pe   = (int)target->query_stats("PE");
    roll = random(20) + 1 + (pe >= 16 ? 2 : pe >= 12 ? 1 : 0);
    if(roll < 16) {
        target->set_property("frozen", 1);
        target->set_property("cannot_move", 1);
        tell_object(target, "Ice encases your limbs! You cannot move!\n");
        call_out("end_freeze", 60, target);
    }
}

void end_freeze(object who) {
    if(!objectp(who)) return;
    who->set_property("frozen", 0);
    who->set_property("cannot_move", 0);
    tell_object(who, "The ice melts away. You can move again.\n");
}

private void fx_negate_mechanics(object target) {
    if(!target) {
        write("Negate what machine?  Syntax: cast negate mechanics at <target>\n");
        return;
    }
    target->set_property("systems_down", 1);
    write("The machine's systems shut down completely!\n");
    tell_object(target, "Your mechanical systems go dead!\n");
    say(this_player()->query_cap_name() + " shuts down all mechanical systems in " +
        (string)target->query_short() + "!");
    call_out("end_negate_mechanics", 60, target);
}

void end_negate_mechanics(object who) {
    if(!objectp(who)) return;
    who->set_property("systems_down", 0);
    tell_object(who, "Your systems come back online.\n");
}

private void fx_restoration_spell(object target) {
    int heal_hp;
    int heal_sdc;
    int heal_mdc;
    int i;
    int level;
    int cur_hp;
    int max_hp;
    int cur_sdc;
    int max_sdc;
    int cur_mdc;
    int max_mdc;
    int new_val;
    if(!target) target = this_player();
    level    = (int)this_player()->query_level();
    if(level < 1) level = 1;
    heal_hp  = 0;
    heal_sdc = 0;
    for(i = 0; i < 2; i++) heal_hp  += random(6) + 1;
    for(i = 0; i < 2; i++) heal_sdc += random(6) + 1;
    heal_mdc = level;
    cur_mdc  = (int)target->query_stats("MDC");
    max_mdc  = (int)target->query_stats("max_MDC");
    if(max_mdc > 0 && cur_mdc < max_mdc) {
        new_val = cur_mdc + heal_mdc;
        if(new_val > max_mdc) new_val = max_mdc;
        target->set_stats("MDC", new_val);
        write("Restoration magic heals " + (string)target->query_cap_name() + ". +" + heal_mdc + " MDC.\n");
        if(target != this_player())
            tell_object(target, "Restoration magic heals you. +" + heal_mdc + " MDC.\n");
        return;
    }
    cur_sdc = (int)target->query_stats("SDC");
    max_sdc = (int)target->query_stats("max_SDC");
    if(max_sdc > 0 && cur_sdc < max_sdc) {
        new_val = cur_sdc + heal_sdc;
        if(new_val > max_sdc) new_val = max_sdc;
        target->set_stats("SDC", new_val);
        write("Restoration magic heals " + (string)target->query_cap_name() + ". +" + heal_sdc + " SDC.\n");
        if(target != this_player())
            tell_object(target, "Restoration magic heals you. +" + heal_sdc + " SDC.\n");
        return;
    }
    cur_hp = (int)target->query_stats("rifts_hp");
    max_hp = (int)target->query_stats("max_rifts_hp");
    new_val = cur_hp + heal_hp;
    if(new_val > max_hp) new_val = max_hp;
    target->set_stats("rifts_hp", new_val);
    write("Restoration magic heals " + (string)target->query_cap_name() + ". +" + heal_hp + " HP.\n");
    if(target != this_player())
        tell_object(target, "Restoration magic heals you. +" + heal_hp + " HP.\n");
}

private void fx_shadow_bolt(object target) {
    int damage;
    int i;
    int cur_mdc;
    int cur_hp;
    if(!target) {
        write("Cast at whom?  Syntax: cast shadow bolt at <target>\n");
        return;
    }
    damage = 0;
    for(i = 0; i < 3; i++) damage += random(6) + 1;
    write("A bolt of writhing shadow energy tears through the air! " + damage + " MDC!\n");
    tell_object(target, this_player()->query_cap_name() + " hurls shadow energy at you!\n");
    say(this_player()->query_cap_name() + " launches a shadow bolt at " +
        (string)target->query_cap_name() + "!");
    if((int)RIFTS_D->is_rifts_race((string)target->query_race())) {
        /* MD on a Rifts being: the MDC pool of an MDC being, x MD_TO_SDC on S.D.C. then HP of any other (mdsdc-20261130) */
        RIFTS_COMBAT_D->apply_md_to_body(target, damage, 0);
    } else {
        cur_hp = (int)target->query_hp() - damage;
        if(cur_hp < 0) { target->set_hp(0); catch(target->die()); }
        else target->set_hp(cur_hp);
    }
}

private void fx_time_slip(object target) {
    if((int)this_player()->query_property("time_slipped")) {
        write("You are already phased out of time.\n");
        return;
    }
    this_player()->set_property("time_slipped", 1);
    write("You phase slightly out of normal time. Physical attacks pass through you!\n");
    say(this_player()->query_cap_name() + " shimmers and becomes slightly translucent!");
    call_out("end_time_slip", 30, this_player());
}

void end_time_slip(object who) {
    if(!objectp(who)) return;
    who->set_property("time_slipped", 0);
    tell_object(who, "You snap back into normal time.\n");
    tell_room(environment(who), who->query_cap_name() + " snaps back into normal time.\n", ({ who }));
}

private void fx_cloud_of_fear(object target) {
    object *contents;
    int i;
    int max_targets;
    int panicked;
    int me;
    int roll;
    write("A terrifying cloud of magical fear erupts from your hands!\n");
    say(this_player()->query_cap_name() + " unleashes a cloud of pure fear!");
    contents    = all_inventory(environment(this_player()));
    max_targets = random(4) + random(4) + 2;
    panicked    = 0;
    for(i = 0; i < sizeof(contents) && panicked < max_targets; i++) {
        if(!living(contents[i])) continue;
        if(contents[i] == this_player()) continue;
        me   = (int)contents[i]->query_stats("ME");
        roll = random(20) + 1 + (me >= 26 ? 3 : me >= 21 ? 2 : me >= 17 ? 1 : 0);
        if(roll >= 14) {
            tell_object(contents[i], "An aura of dread surrounds you, but you resist!\n");
            continue;
        }
        contents[i]->set_property("panicking", 1);
        contents[i]->stop_fight();
        tell_object(contents[i], "Overwhelming fear grips your mind! You must flee!\n");
        call_out("end_fear", 240, contents[i]);
        panicked++;
    }
    if(panicked > 0)
        write(panicked + " beings flee in terror!\n");
    else
        write("None of your enemies succumb to fear.\n");
}

void end_fear(object who) {
    if(!objectp(who)) return;
    who->remove_property("feared");
    who->set_property("panicking", 0);
    tell_object(who, "The magical fear fades. Your courage returns.\n");
}

private void fx_dispel_barrier(object target) {
    object room;
    room = environment(this_player());
    if(!room) return;
    room->set_property("magic_barrier", 0);
    room->set_property("ward_active", 0);
    room->set_property("protection_circle", 0);
    write("A pulse of dispelling magic sweeps the area. Magical barriers dissolve!\n");
    say(this_player()->query_cap_name() + " dispels the magical barriers here!");
}

private void fx_invincible_armor(object target) {
    int cur_mdc;
    if((int)this_player()->query_property("invincible_armor")) {
        write("Your invincible armor is already active.\n");
        return;
    }
    this_player()->set_property("invincible_armor", 200);
    RIFTS_COMBAT_D->add_armor_field(this_player(), "spell:invincible", 200,
        300, "invincible armor");
    write("A crackling shell of magical force surrounds you completely: +200 MDC!\n");
    say(this_player()->query_cap_name() + " is enclosed in crackling invincible magical armor!");
    call_out("end_invincible_armor", 300, this_player());
}

void end_invincible_armor(object who) {
    int mdc_val;
    int armor_val;
    if(!objectp(who)) return;
    if(!(int)who->query_property("invincible_armor")) return;
    who->set_property("invincible_armor", 0);
    RIFTS_COMBAT_D->remove_armor_field(who, "spell:invincible");
    tell_object(who, "Your invincible armor field collapses.\n");
}

private void fx_mystic_portal(object target) {
    if((int)this_player()->query_property("portal_active")) {
        write("You already have an active portal.\n");
        return;
    }
    this_player()->set_property("portal_active", 1);
    write("You stretch the fabric of space, tearing open a shimmering doorway.\n"
          "A gateway between two points appears before you.\n");
    say(this_player()->query_cap_name() + " tears open a shimmering mystic portal!");
    call_out("end_mystic_portal", 120, this_player());
}

void end_mystic_portal(object who) {
    if(!objectp(who)) return;
    who->set_property("portal_active", 0);
    tell_object(who, "The mystic portal closes.\n");
    if(objectp(environment(who)))
        tell_room(environment(who), "A shimmering portal collapses and vanishes.\n", ({ who }));
}

private void fx_protection_circle(object target) {
    object room;
    room = environment(this_player());
    if(!room) return;
    room->set_property("protection_circle", 1);
    write("You inscribe a glowing circle. Supernatural beings cannot enter!\n");
    say(this_player()->query_cap_name() + " creates a glowing circle of protection!");
    call_out("end_protection_circle", 600, room);
}

void end_protection_circle(object room) {
    if(!objectp(room)) return;
    room->set_property("protection_circle", 0);
    tell_room(room, "The protection circle fades.\n");
}

private void fx_energy_drain(object target) {
    int drain_ppe;
    int i;
    int target_ppe;
    int caster_ppe;
    int max_caster_ppe;
    int pe;
    int roll;
    int new_val;
    if(!target) {
        write("Drain whom?  Syntax: cast energy drain at <target>\n");
        return;
    }
    if(!living(target)) {
        write("Energy drain only works on living beings.\n");
        return;
    }
    pe   = (int)target->query_stats("PE");
    roll = random(20) + 1 + (pe >= 16 ? 2 : pe >= 12 ? 1 : 0);
    if(roll >= 15) {
        tell_object(target, "You feel your energy surge away, then snap back as you resist!\n");
        write(target->query_cap_name() + " resists the energy drain!\n");
        return;
    }
    drain_ppe = 0;
    for(i = 0; i < 2; i++) drain_ppe += random(6) + 1;
    target_ppe = (int)target->query_stats("PPE");
    if(target_ppe < drain_ppe) drain_ppe = target_ppe;
    target->set_stats("PPE", target_ppe - drain_ppe);
    caster_ppe     = (int)this_player()->query_stats("PPE");
    max_caster_ppe = (int)this_player()->query_stats("max_PPE");
    new_val = caster_ppe + drain_ppe;
    if(new_val > max_caster_ppe) new_val = max_caster_ppe;
    this_player()->set_stats("PPE", new_val);
    write("You drain " + drain_ppe + " PPE from " + (string)target->query_cap_name() + "!\n");
    tell_object(target, this_player()->query_cap_name() +
        " drains your magical energy! -" + drain_ppe + " PPE!\n");
    say(this_player()->query_cap_name() + " drains magical energy from " +
        (string)target->query_cap_name() + "!");
}

private void fx_eyes_of_thoth(object target) {
    if((int)this_player()->query_property("eyes_of_thoth")) {
        write("You can already read all languages.\n");
        return;
    }
    this_player()->set_property("eyes_of_thoth", 1);
    write("Knowledge floods your mind. You can now read any language, inscription, or alien text!\n");
    say(this_player()->query_cap_name() + "'s eyes glow with the light of Thoth!");
    call_out("end_eyes_of_thoth", 3600, this_player());
}

void end_eyes_of_thoth(object who) {
    if(!objectp(who)) return;
    who->set_property("eyes_of_thoth", 0);
    tell_object(who, "The magical comprehension of all languages fades.\n");
}

private void fx_locate_spell(object target) {
    if(!target) {
        write("Locate whom?  Syntax: cast locate at <target>\n");
        return;
    }
    if(!living(target)) {
        write("Locate only works on living beings.\n");
        return;
    }
    write("Your magical senses lock onto " + (string)target->query_cap_name() + ".\n");
    if(objectp(environment(target)))
        write("They are in: " + (string)environment(target)->query_short() + "\n");
    else
        write("Their location cannot be determined.\n");
}

private void fx_mass_confusion(object target) {
    object *contents;
    int i;
    int confused;
    int iq;
    int roll;
    write("Swirling magical energy clouds the minds of all nearby!\n");
    say(this_player()->query_cap_name() + " releases a cloud of mass confusion!");
    contents = all_inventory(environment(this_player()));
    confused = 0;
    for(i = 0; i < sizeof(contents); i++) {
        if(!living(contents[i])) continue;
        if(contents[i] == this_player()) continue;
        iq   = (int)contents[i]->query_stats("IQ");
        roll = random(20) + 1 + (iq >= 16 ? 2 : iq >= 12 ? 1 : 0);
        if(roll >= 15) {
            tell_object(contents[i], "A wave of confusion washes over you, but you shake it off!\n");
            continue;
        }
        contents[i]->set_property("confused", 1);
        tell_object(contents[i], "Your mind goes blank! You wander aimlessly!\n");
        call_out("end_confusion", 240, contents[i]);
        confused++;
    }
    if(confused > 0)
        write(confused + " beings are confused and wandering aimlessly!\n");
    else
        write("Everyone resists the confusion.\n");
}

void end_confusion(object who) {
    if(!objectp(who)) return;
    who->set_property("confused", 0);
    tell_object(who, "Your mind clears.\n");
}

private void fx_negate_magic(object target) {
    int mdc_val;
    int armor_val;
    if(!target) {
        write("Negate magic on whom?  Syntax: cast negate magic at <target>\n");
        return;
    }
    if((int)target->query_property("ithan_armor")) {
        target->set_property("ithan_armor", 0);
        RIFTS_COMBAT_D->remove_armor_field(target, "spell:ithan");
        write("The Armor of Ithan on " + (string)target->query_cap_name() + " is negated!\n");
        tell_object(target, "Your magical armor is negated!\n");
        return;
    }
    if((int)target->query_property("invincible_armor")) {
        target->set_property("invincible_armor", 0);
        RIFTS_COMBAT_D->remove_armor_field(target, "spell:invincible");
        write("The Invincible Armor on " + (string)target->query_cap_name() + " is negated!\n");
        tell_object(target, "Your invincible armor is shattered!\n");
        return;
    }
    if((int)target->query_property("invisible_spell")) {
        target->set_property("invisible_spell", 0);
        write("The invisibility on " + (string)target->query_cap_name() + " is negated!\n");
        tell_object(target, "Your invisibility fails!\n");
        return;
    }
    write("The magic on " + (string)target->query_cap_name() +
          " resists negation, or no active magic was detected.\n");
}

private void fx_rift_walk(object target) {
    object room;
    room = environment(this_player());
    if(!room) return;
    if(!(int)RIFTS_D->room_on_ley_line(room) &&
       !(int)room->query_property("rift_active")) {
        write("You are not near an active ley line or rift. "
              "Rift Walk requires a ley line within one mile.\n");
        return;
    }
    write("You step into the ley line and reality tears apart around you.\n"
          "In a moment of infinite darkness you are transported to your destination.\n");
    say(this_player()->query_cap_name() + " steps into the ley line and vanishes in a blaze of light!");
}

/* ── Level 9 spell handlers ────────────────────────────────────────────────── */

private void fx_meta_superior(object target) {
    int level;
    int dur;
    if((int)this_player()->query_property("metamorphed") ||
       (int)this_player()->query_property("meta_superior")) {
        write("You are already transformed.\n");
        return;
    }
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    dur = level * 600;
    this_player()->set_property("meta_superior", 1);
    write("Your body becomes fluid, reshaping into a large and powerful creature form!\n"
          "You can become any creature up to 10 times your own size.\n"
          "You retain all psionic abilities in this form.\n");
    say(this_player()->query_cap_name() + " undergoes a powerful metamorphosis!");
    call_out("end_meta_superior", dur, this_player());
}

void end_meta_superior(object who) {
    if(!objectp(who)) return;
    who->set_property("meta_superior", 0);
    tell_object(who, "The superior metamorphosis fades. You return to your natural form.\n");
    tell_room(environment(who),
        who->query_cap_name() + " reverts to normal form.\n", ({ who }));
}

private void fx_create_zombie(object target) {
    int level;
    int max_zombies;
    int cur_zombies;
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    max_zombies = level / 2;
    if(max_zombies < 1) max_zombies = 1;
    cur_zombies = (int)this_player()->query_property("zombie_count");
    if(cur_zombies >= max_zombies) {
        write("You already control the maximum number of zombies for your level (" +
              max_zombies + ").\n");
        return;
    }
    this_player()->set_property("zombie_count", cur_zombies + 1);
    write("You channel necromantic energy into the corpse. It shudders and rises!\n"
          "A mindless zombie servant stands ready to obey your commands.\n"
          "You now control " + (cur_zombies + 1) + " of " + max_zombies + " zombie(s).\n");
    say(this_player()->query_cap_name() + " animates a corpse! A zombie rises!");
}

private void fx_amulet_spell(object target) {
    if(!target) {
        write("Enchant what? Syntax: cast amulet at <object in inventory>\n");
        return;
    }
    if(living(target)) {
        write("Amulet can only enchant objects, not living beings.\n");
        return;
    }
    if((int)target->query_property("amulet_enchanted")) {
        write("That object is already enchanted.\n");
        return;
    }
    target->set_property("amulet_enchanted", 1);
    target->set_property("save_bonus", 2);
    write("You inscribe glowing runes of protection on " + (string)target->query_short() +
          ".\nIt shimmers briefly. +2 to saves while carried.\n");
    say(this_player()->query_cap_name() + " enchants " + (string)target->query_short() +
        " as a protective amulet!");
}

private void fx_summon_fog(object target) {
    object room;
    int level;
    int dur;
    room = environment(this_player());
    if(!room) return;
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    dur = level * 600;
    if((int)room->query_property("magical_fog")) {
        write("Magical fog already fills this area.\n");
        return;
    }
    room->set_property("magical_fog", 1);
    write("Thick magical fog rolls in from nowhere, cutting visibility to near zero!\n");
    say(this_player()->query_cap_name() + " summons a blinding magical fog!");
    call_out("end_summon_fog", dur, room);
}

void end_summon_fog(object room) {
    if(!objectp(room)) return;
    room->set_property("magical_fog", 0);
    tell_room(room, "The magical fog slowly lifts.\n");
}

private void fx_teleport_spell(object target) {
    string dest;
    int level;
    int fail_chance;
    int roll;
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    fail_chance = 10 - level;
    if(fail_chance < 1) fail_chance = 1;
    roll = random(100) + 1;
    dest = (string)this_player()->getenv("recall_point");
    /* fixes-20261201 (probe spellcheck2, run suite-20261201-025440-5aa449): the default was
       /domains/Praxis/praxis, which does not exist, and nothing sets recall_point, so every cast wrote a
       '*call_other() couldn't find object' error, left the caster where they stood and still said they
       arrived. The default is now the Praxis square, the game's start room (ROOM_START, secure/include/rooms.h)
       (delegated default, owner may override); a destination that cannot be reached says so. */
    if(!dest || !sizeof(dest)) dest = "/domains/Praxis/square";
    if(catch(load_object(dest)) || !find_object(dest)) {
        write("The teleportation fails: your destination cannot be reached.\n");
        return;
    }
    write("Reality tears around you. In a flash of light, you vanish!\n");
    say(this_player()->query_cap_name() + " vanishes in a flash of teleportation!");
    this_player()->stop_fight();
    if(this_player()->move(dest)) {
        write("The teleportation fails and you remain where you are.\n");
        return;
    }
    if(roll <= fail_chance)
        write("The teleportation goes slightly wrong! You materialize a few feet off target.\n");
    else
        write("You materialize at your destination.\n");
}

private void fx_energy_disruption(object target) {
    object room;
    object *contents;
    int i;
    int dur;
    room = environment(this_player());
    if(!room) return;
    dur = (random(6) + 1) * 15;
    room->set_property("energy_disrupted", 1);
    write("A pulse of disruption energy ripples through the area! "
          "Electronic and energy systems fail!\n");
    say(this_player()->query_cap_name() + " unleashes a pulse of energy disruption!");
    contents = all_inventory(room);
    for(i = 0; i < sizeof(contents); i++) {
        if(!living(contents[i])) continue;
        if(contents[i] == this_player()) continue;
        contents[i]->set_property("systems_disrupted", 1);
        tell_object(contents[i], "Your electronic systems flicker and fail!\n");
        call_out("end_disruption_one", dur, contents[i]);
    }
    call_out("end_energy_disruption", dur, room);
}

void end_disruption_one(object who) {
    if(!objectp(who)) return;
    who->set_property("systems_disrupted", 0);
    tell_object(who, "Your electronic systems come back online.\n");
}

void end_energy_disruption(object room) {
    if(!objectp(room)) return;
    room->set_property("energy_disrupted", 0);
    tell_room(room, "The energy disruption fades. Electronic systems come back online.\n");
}

/* ── Level 10 spell handlers ────────────────────────────────────────────────── */

private void fx_life_drain(object target) {
    int pe;
    int roll;
    int i;
    int drain;
    int cur_hp;
    int new_hp;
    int caster_hp;
    int caster_max;
    int gain;
    if(!target) {
        write("Drain whom? Syntax: cast life drain at <target>\n");
        return;
    }
    if(!living(target)) {
        write("Life drain only works on living beings.\n");
        return;
    }
    pe   = (int)target->query_stats("PE");
    roll = random(20) + 1 + (pe >= 16 ? 2 : pe >= 12 ? 1 : 0);
    if(roll >= 16) {
        tell_object(target, "A cold sensation passes through you, but you resist!\n");
        write(target->query_cap_name() + " resists the life drain!\n");
        return;
    }
    drain = 0;
    for(i = 0; i < 4; i++) drain += random(6) + 1;
    cur_hp = (int)target->query_stats("rifts_hp");
    new_hp = cur_hp - drain;
    if(new_hp < 0) new_hp = 0;
    target->set_stats("rifts_hp", new_hp);
    gain       = drain / 2;
    caster_hp  = (int)this_player()->query_stats("rifts_hp");
    caster_max = (int)this_player()->query_stats("max_rifts_hp");
    new_hp = caster_hp + gain;
    if(new_hp > caster_max) new_hp = caster_max;
    this_player()->set_stats("rifts_hp", new_hp);
    write("You drain " + drain + " HP from " + (string)target->query_cap_name() +
          "! You gain " + gain + " HP.\n");
    tell_object(target, this_player()->query_cap_name() +
        " drains your life force! -" + drain + " HP!\n");
    say(this_player()->query_cap_name() + " drains life force from " +
        (string)target->query_cap_name() + "!");
    if(new_hp <= 0) catch(target->die());
}

private void fx_circle_superior(object target) {
    object room;
    int level;
    int dur;
    room = environment(this_player());
    if(!room) return;
    if((int)room->query_property("circle_superior")) {
        write("A superior circle of protection is already active here.\n");
        return;
    }
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    dur = level * 1800;
    room->set_property("circle_superior", 1);
    room->set_property("protection_circle", 1);
    write("You inscribe a glowing circle of supreme protection.\n"
          "No supernatural being may enter or leave. Magic attacks from outside are blocked!\n");
    say(this_player()->query_cap_name() + " creates a superior circle of protection!");
    call_out("end_circle_superior", dur, room);
}

void end_circle_superior(object room) {
    if(!objectp(room)) return;
    room->set_property("circle_superior", 0);
    room->set_property("protection_circle", 0);
    tell_room(room, "The superior circle of protection fades.\n");
}

private void fx_create_scroll(object target) {
    string spell_name;
    if(!target) {
        write("Encode onto what? Syntax: cast create magic scroll at <parchment>\n");
        return;
    }
    if(living(target)) {
        write("Scrolls must be made from parchment or paper, not living beings.\n");
        return;
    }
    if((int)target->query_property("magic_scroll")) {
        write("That is already a magic scroll.\n");
        return;
    }
    spell_name = (string)this_player()->getenv("last_spell_cast");
    if(!spell_name || !sizeof(spell_name)) spell_name = "unknown spell";
    target->set_property("magic_scroll", 1);
    target->set_property("scroll_spell", spell_name);
    write("You channel magical knowledge into the parchment.\n"
          "It glows briefly as the spell is encoded.\n"
          "The scroll can now be used by anyone to cast: " + spell_name + "\n");
    say(this_player()->query_cap_name() + " creates a magic scroll!");
}

private void fx_fly_eagle(object target) {
    object who;
    int level;
    int dur;
    if(!target) who = this_player();
    else who = target;
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    dur = level * 1800;
    if((int)who->query_property("flying_eagle")) {
        write((who == this_player() ? "You are" :
               (string)who->query_cap_name() + " is") +
              " already flying like an eagle.\n");
        return;
    }
    who->set_property("flying_eagle", 1);
    who->set_property("flying_magic", 1);
    if(who == this_player()) {
        write("Eagle-like wings of magical force carry you upward at 100 mph!\n");
        say(this_player()->query_cap_name() + " soars upward on magical wings!");
    } else {
        write((string)who->query_cap_name() + " is lifted on magical eagle wings!\n");
        tell_object(who, "Magical wings carry you upward at 100 mph!\n");
        say(this_player()->query_cap_name() + " grants " +
            (string)who->query_cap_name() + " the gift of flight!");
    }
    call_out("end_fly_eagle", dur, who);
}

void end_fly_eagle(object who) {
    if(!objectp(who)) return;
    who->set_property("flying_eagle", 0);
    who->set_property("flying_magic", 0);
    tell_object(who, "The eagle flight magic fades. You descend to the ground.\n");
}

private void fx_turn_dead_sup(object target) {
    object *contents;
    int i;
    int level;
    int max_destroyed;
    int destroyed;
    int me;
    int roll;
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    max_destroyed = 0;
    for(i = 0; i < level; i++) max_destroyed += random(6) + 1;
    write("You channel divine power against the undead!\n");
    say(this_player()->query_cap_name() + " channels power to destroy the undead!");
    contents  = all_inventory(environment(this_player()));
    destroyed = 0;
    for(i = 0; i < sizeof(contents) && destroyed < max_destroyed; i++) {
        if(!living(contents[i])) continue;
        if(contents[i] == this_player()) continue;
        if(!(int)contents[i]->query_property("undead")) continue;
        me   = (int)contents[i]->query_stats("ME");
        roll = random(20) + 1 + (me >= 26 ? 3 : me >= 21 ? 2 : me >= 17 ? 1 : 0);
        if((int)contents[i]->query_property("powerful_undead") && roll >= 14) {
            tell_object(contents[i], "Holy power washes over you, but you resist!\n");
            continue;
        }
        tell_object(contents[i], "Divine energy tears through your undead form!\n");
        catch(contents[i]->die());
        destroyed++;
    }
    if(destroyed > 0)
        write(destroyed + " undead destroyed!\n");
    else
        write("No undead here were destroyed.\n");
}

private void fx_impervious_mdce(object target) {
    int level;
    int dur;
    if((int)this_player()->query_property("impervious_mdce")) {
        write("You are already impervious to MDC energy attacks.\n");
        return;
    }
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    dur = level * 120;
    this_player()->set_property("impervious_mdce", 1);
    write("A shimmering field envelops you. MDC energy weapons and magical energy "
          "pass through you harmlessly!\n");
    say(this_player()->query_cap_name() + " becomes impervious to MDC energy attacks!");
    call_out("end_impervious_mdce", dur, this_player());
}

void end_impervious_mdce(object who) {
    if(!objectp(who)) return;
    who->set_property("impervious_mdce", 0);
    tell_object(who, "Your MDC energy immunity fades.\n");
}

/* ── Level 11 spell handlers ────────────────────────────────────────────────── */

private void fx_dim_envelope(object target) {
    int level;
    int dur;
    int capacity;
    if(!target) {
        write("Enchant what object? Syntax: cast dimensional envelope at <container>\n");
        return;
    }
    if(living(target)) {
        write("Dimensional envelope can only be applied to objects.\n");
        return;
    }
    if((int)target->query_property("dim_envelope")) {
        write("That object already has a dimensional envelope.\n");
        return;
    }
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    dur      = level * 86400;
    capacity = level * 30;
    target->set_property("dim_envelope", 1);
    target->set_property("dim_envelope_capacity", capacity);
    write("You fold dimensional space around " + (string)target->query_short() +
          ".\nIt now contains a pocket dimension with " + capacity + " cubic feet of storage.\n");
    say(this_player()->query_cap_name() + " creates a dimensional envelope in " +
        (string)target->query_short() + "!");
    call_out("end_dim_envelope", dur, target);
}

void end_dim_envelope(object item) {
    object env;
    if(!objectp(item)) return;
    item->set_property("dim_envelope", 0);
    item->set_property("dim_envelope_capacity", 0);
    env = environment(item);
    if(objectp(env) && living(env))
        tell_object(env,
            "The dimensional envelope in " + (string)item->query_short() + " collapses.\n");
}

private void fx_soul_drain(object target) {
    int me;
    int roll;
    int drain;
    int cur_me;
    if(!target) {
        write("Drain whom? Syntax: cast soul drain at <target>\n");
        return;
    }
    if(!living(target)) {
        write("Soul drain only works on living beings.\n");
        return;
    }
    me   = (int)target->query_stats("ME");
    roll = random(20) + 1 + (me >= 26 ? 3 : me >= 21 ? 2 : me >= 17 ? 1 : 0);
    if(roll >= 18) {
        tell_object(target, "A cold mental force probes you, but your will holds!\n");
        write(target->query_cap_name() + " resists the soul drain!\n");
        return;
    }
    drain  = random(6) + 1;
    cur_me = (int)target->query_stats("ME");
    if(drain >= cur_me) drain = cur_me - 1;
    if(drain < 0) drain = 0;
    target->set_stats("ME", cur_me - drain);
    write("You tear away " + drain + " points of " + (string)target->query_cap_name() +
          "'s mental essence! -" + drain + " ME.\n");
    tell_object(target, this_player()->query_cap_name() +
        " drains your soul! -" + drain + " ME!\n");
    say(this_player()->query_cap_name() + " drains the soul of " +
        (string)target->query_cap_name() + "!");
}

private void fx_mystic_fulcrum(object target) {
    int level;
    int dur;
    if((int)this_player()->query_property("mystic_fulcrum")) {
        write("Your mystic fulcrum is already active.\n");
        return;
    }
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    dur = level * 240;
    this_player()->set_property("mystic_fulcrum", 1);
    write("Your connection to the ley lines snaps taut. All your spells are doubled in power!\n"
          "Warning: spell PPE costs are also doubled while the fulcrum is active.\n");
    say(this_player()->query_cap_name() + " channels the mystic fulcrum!");
    call_out("end_mystic_fulcrum", dur, this_player());
}

void end_mystic_fulcrum(object who) {
    if(!objectp(who)) return;
    who->set_property("mystic_fulcrum", 0);
    tell_object(who, "The mystic fulcrum releases. Your connection to the ley lines normalizes.\n");
}

private void fx_animate_object(object target) {
    string obj_name;
    if(!target) {
        write("Animate what? Syntax: cast animate object at <object>\n");
        return;
    }
    if(living(target)) {
        write("That is already alive.\n");
        return;
    }
    if((int)target->query_property("animated")) {
        write("That object is already animated.\n");
        return;
    }
    obj_name = (string)target->query_short();
    if(!obj_name || !sizeof(obj_name)) obj_name = "the object";
    target->set_property("animated", 1);
    write(obj_name + " lurches to life, moving under your mental direction!\n"
          "It has the strength of PS 20 and 50 SDC.\n");
    say(this_player()->query_cap_name() + " animates " + obj_name + "!");
    call_out("end_animate_object", 300, target);
}

void end_animate_object(object item) {
    object env;
    if(!objectp(item)) return;
    item->set_property("animated", 0);
    env = environment(item);
    if(objectp(env))
        tell_room(env, (string)item->query_short() + " goes still.\n");
}

private void fx_anti_magic_cloud(object target) {
    object room;
    int level;
    int dur;
    room = environment(this_player());
    if(!room) return;
    if((int)room->query_property("anti_magic_cloud")) {
        write("An anti-magic cloud is already active here.\n");
        return;
    }
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    dur = level * 600;
    room->set_property("anti_magic_cloud", 1);
    write("A shimmering cloud of null-magic energy fills the area!\n"
          "ALL magic is suppressed here, including your own spells and magic items.\n");
    say(this_player()->query_cap_name() +
        " unleashes an anti-magic cloud! All magic fails here!");
    call_out("end_anti_magic_cloud", dur, room);
}

void end_anti_magic_cloud(object room) {
    if(!objectp(room)) return;
    room->set_property("anti_magic_cloud", 0);
    tell_room(room, "The anti-magic cloud dissipates. Magic flows freely again.\n");
}

/* ── Level 12 spell handlers ────────────────────────────────────────────────── */

private void fx_rift_dim_pocket(object target) {
    int level;
    int dur;
    if((int)this_player()->query_property("rifted_pocket")) {
        write("You are already in a dimensional pocket rift.\n");
        return;
    }
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    dur = level * 600;
    this_player()->set_property("rifted_pocket", 1);
    this_player()->set_property("invisible_spell", 1);
    write("You step sideways into the fabric of reality.\n"
          "The world becomes faint and translucent around you.\n"
          "You are invisible and intangible. You can observe but not interact.\n");
    say(this_player()->query_cap_name() +
        " steps sideways into a dimensional pocket -- and vanishes!");
    call_out("end_rift_dim_pocket", dur, this_player());
}

void end_rift_dim_pocket(object who) {
    if(!objectp(who)) return;
    who->set_property("rifted_pocket", 0);
    who->set_property("invisible_spell", 0);
    tell_object(who, "You step back into normal reality.\n");
    tell_room(environment(who),
        who->query_cap_name() +
        " steps back into existence from a dimensional pocket.\n",
        ({ who }));
}

private void fx_resurrection_spell(object target) {
    int pe_loss;
    int i;
    int cur_pe;
    int max_hp;
    int max_sdc;
    pe_loss = 0;
    for(i = 0; i < 2; i++) pe_loss += random(6) + 1;
    cur_pe = (int)this_player()->query_stats("PE");
    this_player()->set_stats("PE", cur_pe - pe_loss);
    write("You pour your life essence into the resurrection ritual.\n"
          "The enormous cost tears away " + pe_loss + " points of PE -- permanently!\n");
    if(!target || living(target)) {
        write("You need to target a recently-dead corpse to resurrect.\n");
        return;
    }
    target->set_property("resurrected", 1);
    max_hp  = (int)target->query_stats("max_rifts_hp");
    max_sdc = (int)target->query_stats("max_SDC");
    if(max_hp > 0) target->set_stats("rifts_hp", max_hp);
    if(max_sdc > 0) target->set_stats("SDC", max_sdc);
    write("Life floods back into " + (string)target->query_short() + "!\n");
    say(this_player()->query_cap_name() + " performs the resurrection! Life returns!");
}

private void fx_create_rift(object target) {
    object room;
    int roll;
    int dur;
    room = environment(this_player());
    if(!room) return;
    if(!(int)RIFTS_D->room_on_ley_line(room) &&
       !(int)room->query_property("rift_active") &&
       !(int)room->query_property("nexus")) {
        write("Create Rift requires proximity to an active ley line or nexus point.\n");
        return;
    }
    dur = (random(6) + 1) * 60;
    room->set_property("rift_active", 1);
    write("Reality tears open! A howling dimensional rift erupts before you!\n"
          "Dimensional energy screams through the opening.\n");
    say(this_player()->query_cap_name() + " tears open a dimensional rift!");
    if(target && living(target) && target != this_player()) {
        roll = (int)target->query_stats("PE") + random(20) + 1;
        if(roll < 18) {
            tell_object(target, "The rift tears at you, sucking you through!\n");
            tell_room(room,
                (string)target->query_cap_name() + " is pulled into the rift!\n",
                ({ this_player(), target }));
            target->stop_fight();
            target->move("/domains/Praxis/wild1");
        } else {
            tell_object(target, "The rift pulls at you, but you resist!\n");
            write(target->query_cap_name() + " resists being pulled into the rift!\n");
        }
    }
    call_out("end_create_rift", dur, room);
}

void end_create_rift(object room) {
    if(!objectp(room)) return;
    room->set_property("rift_active", 0);
    tell_room(room, "The dimensional rift howls and collapses with a thunderclap.\n");
}

private void fx_time_hole(object target) {
    int pe;
    int roll;
    int dur;
    if(!target) {
        write("Cast at whom? Syntax: cast time hole at <target>\n");
        return;
    }
    if(!living(target)) {
        write("Time hole only works on living beings.\n");
        return;
    }
    pe   = (int)target->query_stats("PE");
    roll = random(20) + 1 + (pe >= 16 ? 2 : pe >= 12 ? 1 : 0);
    if(roll >= 18) {
        tell_object(target,
            "You feel time distort around you, but your will pushes through!\n");
        write(target->query_cap_name() + " resists the time hole!\n");
        return;
    }
    dur = (random(4) + 1) * 15;
    target->set_property("time_frozen", 1);
    target->set_property("stunned", 1);
    write("A bubble of distorted time forms around " + (string)target->query_cap_name() +
          "! They are frozen in temporal stasis!\n");
    tell_object(target, "Time stops! You are frozen in a temporal bubble!\n");
    say(this_player()->query_cap_name() + " traps " + (string)target->query_cap_name() +
        " in a time hole!");
    call_out("end_time_hole", dur, target);
}

void end_time_hole(object who) {
    if(!objectp(who)) return;
    who->set_property("time_frozen", 0);
    who->set_property("stunned", 0);
    tell_object(who, "The temporal bubble dissolves. Time resumes normally.\n");
    tell_room(environment(who),
        who->query_cap_name() + " is released from the time hole.\n", ({ who }));
}

/* ── Level 13-15 spell handlers ────────────────────────────────────────────── */

private void fx_close_rift(object target) {
    object room;
    int level;
    room  = environment(this_player());
    if(!room) return;
    level = (int)this_player()->query_level();
    if(level < 13) {
        write("You must be at least 13th level to permanently seal a rift.\n");
        return;
    }
    if(!(int)room->query_property("rift_active") &&
       !(int)room->query_property("dimensional_bleed")) {
        write("There is no open rift here to close.\n");
        return;
    }
    room->set_property("rift_active", 0);
    room->set_property("rift_sealed", 1);
    room->set_property("dimensional_bleed", 0);
    write("You pour your will into the tear in dimensional space, forcing it closed!\n"
          "Reality knits shut. The rift is permanently sealed.\n");
    say(this_player()->query_cap_name() +
        " seals a dimensional rift! Reality mends itself!");
}

private void fx_create_golem(object target) {
    if((int)this_player()->query_property("golem_count") >= 1) {
        write("You can only control one golem at a time.\n");
        return;
    }
    this_player()->set_property("golem_count", 1);
    write("You channel animating force into the stone, infusing it with magical life!\n"
          "The massive golem lurches upright, ready to obey.\n"
          "Golem: MDC 200, PS 40 (supernatural), AR 16, APM 3.\n");
    say(this_player()->query_cap_name() +
        " animates a massive stone golem! It rises to serve!");
}

private void fx_calling_spell(object target) {
    int roll;
    roll = random(20) + 1;
    write("You project your will across dimensional barriers,\n"
          "reaching for a specific named supernatural being...\n");
    say(this_player()->query_cap_name() +
        " extends their will across the dimensional planes!");
    if(roll >= 14) {
        write("The call reaches across the planes but the being resists!\n"
              "A powerful will pushes back against the summons.\n");
    } else {
        write("The dimensional barriers shudder! Your call tears through!\n"
              "The named being stirs, compelled to seek you out.\n"
              "(The called being will arrive within 1d6 hours.)\n");
    }
}

private void fx_dim_lock(object target) {
    object room;
    int level;
    int dur;
    room = environment(this_player());
    if(!room) return;
    if((int)room->query_property("dim_lock")) {
        write("A dimensional lock is already active here.\n");
        return;
    }
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    dur = level * 86400;
    room->set_property("dim_lock", 1);
    room->set_property("no_teleport", 1);
    room->set_property("no_rifts", 1);
    write("You inscribe invisible sigils in the air, locking the dimensional fabric!\n"
          "No rifts, teleportation, or dimensional travel can occur in this area.\n");
    say(this_player()->query_cap_name() +
        " seals the dimensional fabric with a Dimensional Lock!");
    call_out("end_dim_lock", dur, room);
}

void end_dim_lock(object room) {
    if(!objectp(room)) return;
    room->set_property("dim_lock", 0);
    room->set_property("no_teleport", 0);
    room->set_property("no_rifts", 0);
    tell_room(room, "The dimensional lock expires. The fabric of space relaxes.\n");
}

private void fx_re_animation(object target) {
    int cur;
    cur = (int)this_player()->query_property("skeleton_count");
    this_player()->set_property("skeleton_count", cur + 1);
    write("You channel necromantic energy into the bones!\n"
          "They knit together and rise as a skeleton warrior!\n"
          "Skeleton: MDC 60, AR 10, two attacks, 2d6 bone weapon.\n"
          "You now control " + (cur + 1) + " skeleton(s).\n");
    say(this_player()->query_cap_name() +
        " raises a skeleton warrior from bleached bones!");
}

private void fx_power_word_kill(object target) {
    int tgt_level;
    int me;
    int me_bonus;
    int roll;
    int damage;
    int i;
    int cur_mdc;
    int cur_hp;
    if(!target) {
        write("Power Word: Kill at whom?  Syntax: cast power word kill at <target>\n");
        return;
    }
    if(!living(target)) {
        write("Power Word: Kill only works on living beings.\n");
        return;
    }
    write("You speak the ancient Word of Ending!\n");
    say(this_player()->query_cap_name() +
        " speaks a word of terrible ancient power!");
    tgt_level = (int)target->query_level();
    if(tgt_level <= 6) {
        me       = (int)target->query_stats("ME");
        me_bonus = (me >= 26 ? 3 : me >= 21 ? 2 : me >= 17 ? 1 : 0);
        roll     = random(20) + 1 + me_bonus;
        if(roll >= 18) {
            tell_object(target,
                "A word of death washes over you, but your will holds!\n");
            write(target->query_cap_name() + " resists the Power Word!\n");
            return;
        }
        tell_object(target, "The Word of Power tears through your being! You die!\n");
        write(target->query_cap_name() + " is instantly slain by the Power Word!\n");
        say(target->query_cap_name() + " is slain by " +
            this_player()->query_cap_name() + "'s Power Word!");
        catch(target->die());
    } else {
        damage = 0;
        for(i = 0; i < 4; i++) damage += (random(6) + 1) * 10;
        tell_object(target,
            "The Power Word tears through you!  " + damage + " MDC!\n");
        write(target->query_cap_name() + " takes " + damage +
              " MDC from the Power Word!\n");
        if((int)RIFTS_D->is_rifts_race((string)target->query_race())) {
            /* MD on a Rifts being: the MDC pool of an MDC being, x MD_TO_SDC on S.D.C. then HP of any other (mdsdc-20261130) */
            RIFTS_COMBAT_D->apply_md_to_body(target, damage, 0);
        } else {
            cur_hp = (int)target->query_hp() - damage;
            if(cur_hp < 0) { target->set_hp(0); catch(target->die()); }
            else target->set_hp(cur_hp);
        }
    }
}

private void fx_create_magic_weapon(object target) {
    if(!target) {
        write("Enchant what?  Syntax: cast create magic weapon at <weapon>\n");
        return;
    }
    if(living(target)) {
        write("Create Magic Weapon can only enchant weapons, not living beings.\n");
        return;
    }
    if((int)target->query_property("magic_weapon")) {
        write("That weapon is already enchanted.\n");
        return;
    }
    target->set_property("magic_weapon", 1);
    target->set_property("magic_weapon_bonus_strike", 2);
    target->set_property("magic_weapon_bonus_mdc", 1);
    write("You pour magical energy into " + (string)target->query_short() + "!\n"
          "It glows with soft magical light as the enchantment takes hold.\n"
          "+2 to strike, +2d6 MDC damage, now counts as an MDC weapon.\n");
    say(this_player()->query_cap_name() + " enchants " +
        (string)target->query_short() + " as a permanent magic weapon!");
}

private void fx_conjure_elemental(object target) {
    string *etypes;
    string etype;
    int level;
    int dur;
    if((int)this_player()->query_property("elemental_bound")) {
        write("You already have an elemental under your command.\n");
        return;
    }
    level  = (int)this_player()->query_level();
    if(level < 1) level = 1;
    dur    = level * 300;
    etypes = ({ "fire", "water", "earth", "air" });
    etype  = etypes[random(4)];
    this_player()->set_property("elemental_bound", 1);
    this_player()->set_property("elemental_type", etype);
    write("You call upon the elemental planes!\n"
          "A " + etype + " elemental materializes before you!\n"
          "Elemental: MDC 150, " + etype + " attack 4d6 MDC, AR 14, APM 4.\n"
          "It obeys your commands for " + (dur / 60) + " minutes.\n");
    say(this_player()->query_cap_name() + " summons a " + etype + " elemental!");
    call_out("end_elemental", dur, this_player());
}

void end_elemental(object who) {
    if(!objectp(who)) return;
    who->set_property("elemental_bound", 0);
    who->set_property("elemental_type", "");
    tell_object(who, "Your elemental returns to its home plane.\n");
    if(objectp(environment(who)))
        tell_room(environment(who),
            who->query_cap_name() + "'s elemental dissolves back to its plane.\n",
            ({ who }));
}

private void fx_seal_rift(object target) {
    object room;
    int level;
    room  = environment(this_player());
    if(!room) return;
    level = (int)this_player()->query_level();
    if(level < 14) {
        write("You must be at least 14th level to permanently seal a nexus point.\n");
        return;
    }
    if(!(int)room->query_property("nexus") &&
       !(int)RIFTS_D->room_on_ley_line(room) &&
       !(int)room->query_property("rift_active")) {
        write("There is no nexus point or ley line here to seal.\n");
        return;
    }
    room->set_property("nexus", 0);
    room->set_property("ley_line", 0);
    room->set_property("rift_active", 0);
    room->set_property("rift_sealed", 1);
    room->set_property("nexus_sealed", 1);
    write("You pour your entire will into the fundamental dimensional fabric!\n"
          "The nexus shudders and collapses with a sound like shattering glass.\n"
          "This nexus is permanently sealed. No rift can open here again.\n");
    say(this_player()->query_cap_name() +
        " permanently seals a nexus point! The dimensional fabric mends itself!");
}

private void fx_wish_spell(object target) {
    write("Reality bends to your will.\n"
          "You have invoked the Wish -- one of the most powerful spells in existence.\n"
          "Scope is subject to admin/GM discretion.\n"
          "Restrictions: cannot raise the permanently dead;\n"
          "  cannot create wealth beyond 1d6x10,000 credits;\n"
          "  cannot permanently destroy a supernatural imbued being.\n"
          "Your wish has been logged for review.\n");
    say(this_player()->query_cap_name() + " invokes the WISH! Reality trembles!");
    catch(write_file("/log/adm/wishes",
        (string)this_player()->query_name() + " invoked wish at " +
        ctime(time()) + "\n"));
}

private void fx_time_warp_age(object target) {
    int me;
    int me_bonus;
    int roll;
    int level;
    int years;
    int cur_mdc;
    int mdc_loss;
    int natural_max;
    int cur_age;
    int sdc_loss;
    int cur_sdc;
    if(!target) {
        write("Age whom?  Syntax: cast time warp age at <target>\n");
        return;
    }
    if(!living(target)) {
        write("Time Warp: Age only works on living beings.\n");
        return;
    }
    me       = (int)target->query_stats("ME");
    me_bonus = (me >= 26 ? 3 : me >= 21 ? 2 : me >= 17 ? 1 : 0);
    roll     = random(20) + 1 + me_bonus;
    if(roll >= 20) {
        tell_object(target,
            "Time itself tries to tear at you, but your will holds firm!\n");
        write(target->query_cap_name() + " resists the Time Warp!\n");
        return;
    }
    level = (int)this_player()->query_level();
    if(level < 1) level = 1;
    years = level * 10;
    write("Temporal energy tears through " + (string)target->query_cap_name() +
          "!  Time advances " + years + " years in a heartbeat!\n");
    tell_object(target,
        "You age " + years + " years in an instant!  Your body withers!\n");
    say(this_player()->query_cap_name() + " warps time around " +
        (string)target->query_cap_name() + "!  They age rapidly!");
    /* mdsdc-20261130: only MDC beings lose MDC; an S.D.C. Rifts being (MDC 0, so it crumbled at once) ages like
       any other being in the branch below (age property, S.D.C. loss, death past the natural lifespan). */
    if((int)RIFTS_D->is_rifts_race((string)target->query_race()) &&
       ((int)RIFTS_D->is_mdc_race((string)target->query_race()) ||
        (int)target->query_property("mdc_creature"))) {
        mdc_loss = years;
        cur_mdc  = (int)target->query_stats("MDC") - mdc_loss;
        if(cur_mdc < 0) cur_mdc = 0;
        target->set_stats("MDC", cur_mdc);
        if(cur_mdc <= 0) {
            write(target->query_cap_name() + " crumbles to dust!\n");
            catch(target->die());
        }
    } else {
        natural_max = 80;
        cur_age     = (int)target->query_property("age");
        if(cur_age + years >= natural_max) {
            write(target->query_cap_name() +
                  " ages past their natural lifespan and collapses!\n");
            catch(target->die());
        } else {
            target->set_property("age", cur_age + years);
            sdc_loss = years / 10;
            if(sdc_loss < 1) sdc_loss = 1;
            cur_sdc  = (int)target->query_stats("SDC") - sdc_loss;
            if(cur_sdc < 0) cur_sdc = 0;
            target->set_stats("SDC", cur_sdc);
            write(target->query_cap_name() + " appears visibly older.\n");
        }
    }
}

private void fx_rift_to_oblivion(object target) {
    int pe;
    int pe_bonus;
    int roll;
    int damage;
    int i;
    int cur_mdc;
    int cur_hp;
    object room;
    if(!target) {
        write("Cast at whom?  Syntax: cast rift to oblivion at <target>\n");
        return;
    }
    if(!living(target)) {
        write("Rift to Oblivion only works on living beings.\n");
        return;
    }
    room = environment(this_player());
    write("You rip a micro-rift directly under " +
          (string)target->query_cap_name() + "!\n");
    say(this_player()->query_cap_name() + " opens a rift to oblivion beneath " +
        (string)target->query_cap_name() + "!");
    pe       = (int)target->query_stats("PE");
    pe_bonus = (pe >= 16 ? 2 : pe >= 12 ? 1 : 0);
    roll     = random(20) + 1 + pe_bonus;
    if(roll >= 20) {
        damage = 0;
        for(i = 0; i < 6; i++) damage += random(6) + 1;
        tell_object(target,
            "The rift tears open beneath you but you leap clear!  " +
            damage + " MDC!\n");
        write(target->query_cap_name() + " escapes the rift!  " + damage + " MDC!\n");
        if((int)RIFTS_D->is_rifts_race((string)target->query_race())) {
            /* MD on a Rifts being: the MDC pool of an MDC being, x MD_TO_SDC on S.D.C. then HP of any other (mdsdc-20261130) */
            RIFTS_COMBAT_D->apply_md_to_body(target, damage, 0);
        } else {
            cur_hp = (int)target->query_hp() - damage;
            if(cur_hp < 0) { target->set_hp(0); catch(target->die()); }
            else target->set_hp(cur_hp);
        }
    } else {
        tell_object(target,
            "The rift tears open directly beneath you!  "
            "You are sucked into oblivion!\n");
        if(objectp(room))
            tell_room(room,
                (string)target->query_cap_name() +
                " is sucked into the rift and vanishes!\n",
                ({ this_player(), target }));
        target->stop_fight();
        target->move("/domains/Praxis/wild1");
    }
}

private void fx_supreme_being(object target) {
    object room;
    int ppe_loss;
    int cur_ppe;
    int max_ppe;
    int i;
    room = environment(this_player());
    if(!room) return;
    if(!(int)room->query_property("nexus") &&
       !(int)RIFTS_D->room_on_ley_line(room)) {
        write("Supreme Being Summoning can only be cast at a ley line nexus point.\n");
        return;
    }
    if((int)this_player()->query_property("supreme_entity_active")) {
        write("You already have a supreme entity answering your call.\n");
        return;
    }
    ppe_loss = 0;
    for(i = 0; i < 4; i++) ppe_loss += (random(4) + 1) * 10;
    max_ppe  = (int)this_player()->query_stats("max_PPE") - ppe_loss;
    if(max_ppe < 0) max_ppe = 0;
    this_player()->set_stats("max_PPE", max_ppe);
    cur_ppe = (int)this_player()->query_stats("PPE");
    if(cur_ppe > max_ppe) cur_ppe = max_ppe;
    this_player()->set_stats("PPE", cur_ppe);
    this_player()->set_property("supreme_entity_active", 1);
    write("The nexus tears wide open!  Reality screams!\n"
          "An entity of incalculable power descends into this world!\n"
          "It will perform ONE task for you, then depart.\n"
          "COST: " + ppe_loss + " maximum PPE permanently lost. (Catastrophic.)\n");
    say(this_player()->query_cap_name() +
        " tears open the nexus!  A supreme entity of god-like power descends!");
    call_out("end_supreme_being", 600, this_player());
}

void end_supreme_being(object who) {
    if(!objectp(who)) return;
    who->set_property("supreme_entity_active", 0);
    tell_object(who, "The supreme entity departs. The nexus falls quiet.\n");
    if(objectp(environment(who)))
        tell_room(environment(who),
            who->query_cap_name() +
            "'s summoned entity departs with a thunderclap.\n",
            ({ who }));
}

/* ---- magic1-20261202 ------------------------------------------------------- */

/* Superhuman Strength: raise P.S. to 30 and P.E. to 24 through stat bonuses (query_stats adds them), never
   lower a stat that is already higher, and add 30 S.D.C. to the current and maximum pool. The amounts added are
   kept on the target so the end takes back exactly what was given. */
private void fx_superhuman_strength(object target) {
    int level, duration, ps, pe, add_ps, add_pe, sdc, max_sdc;
    string tname;

    if(!target) target = this_player();
    if(target != this_player() && environment(target) != environment(this_player())) {
        write("You must touch " + (string)target->query_cap_name() + " to cast that.\n");
        return;
    }
    if((int)target->query_property("superhuman_strength_active")) {
        write((target == this_player() ? "You are" : (string)target->query_cap_name() + " is") +
              " already under superhuman strength.\n");
        return;
    }
    level    = (int)this_player()->query_level();
    if(level < 1) level = 1;
    duration = 30 * level;
    tname    = (string)target->query_cap_name();
    ps = (int)target->query_stats("PS");
    pe = (int)target->query_stats("PE");
    add_ps = (ps < 30) ? 30 - ps : 0;
    add_pe = (pe < 24) ? 24 - pe : 0;
    if(add_ps) target->add_stat_bonus("PS", add_ps);
    if(add_pe) target->add_stat_bonus("PE", add_pe);
    max_sdc = (int)target->query_stats("max_SDC");
    sdc     = (int)target->query_stats("SDC");
    target->set_stats("max_SDC", max_sdc + 30);
    target->set_stats("SDC", sdc + 30);
    target->set_property("superhuman_strength_active", 1);
    target->set_property("superhuman_strength_bonus", ({ add_ps, add_pe, 30 }));
    tell_object(target, "Strength floods your limbs.\n");
    if(target != this_player()) write("You touch " + tname + " and lend them superhuman strength.\n");
    if(environment(target)) say(tname + " looks suddenly more powerful.", ({ target }));
    call_out("end_superhuman_strength", duration, target);
}

/* Take back what fx_superhuman_strength gave. The S.D.C. pool loses its 30 maximum; the current S.D.C. is kept
   unless it is now above the maximum (delegated default 2026-12-02, recorded in docs/owner-decisions.md). */
void end_superhuman_strength(object who) {
    mixed b;
    int sdc, max_sdc;

    if(!objectp(who) || !(int)who->query_property("superhuman_strength_active")) return;
    b = who->query_property("superhuman_strength_bonus");
    if(pointerp(b) && sizeof(b) == 3) {
        if(b[0]) who->add_stat_bonus("PS", -b[0]);
        if(b[1]) who->add_stat_bonus("PE", -b[1]);
        max_sdc = (int)who->query_stats("max_SDC") - b[2];
        if(max_sdc < 0) max_sdc = 0;
        who->set_stats("max_SDC", max_sdc);
        sdc = (int)who->query_stats("SDC");
        if(sdc > max_sdc) who->set_stats("SDC", max_sdc);
    }
    who->remove_property("superhuman_strength_bonus");
    who->remove_property("superhuman_strength_active");
    tell_object(who, "Your superhuman strength fades.\n");
}

/* Negate Poison/Toxin: the poison in the bloodstream stops (std/living.c poisoning). No healing. */
private void fx_negate_poison(object target) {
    int p;
    string tname;

    if(!target) target = this_player();
    if(target != this_player() && environment(target) != environment(this_player())) {
        write("You must touch " + (string)target->query_cap_name() + " to cast that.\n");
        return;
    }
    tname = (string)target->query_cap_name();
    p = (int)target->query_poisoning();
    if(p <= 0) {
        write((target == this_player() ? "You are" : tname + " is") + " not poisoned.\n");
        return;
    }
    target->add_poisoning(-p);
    tell_object(target, "The poison in your blood turns inert.\n");
    if(target != this_player()) write("You touch " + tname + " and the poison in their blood turns inert.\n");
}

/* ── guidespells2-20261210 (owner 2026-12-10): Climb, Concealment, Fuel Flame, Fool's Gold, Ley Line Transmission,
   Seal, Sleep, from the guide text only. Properties hold the state; nothing is saved over logout or reboot. ─────── */

/* A spell with nothing to act on gives its P.P.E. back (a godling paid nothing). */
private void refund_ppe(string spell) {
    mapping s;

    if(lower_case("" + (string)this_player()->query_race()) == "godling") return;
    s = query_spell(spell);
    if(!s) return;
    this_player()->set_stats("PPE", (int)this_player()->query_stats("PPE") + (int)s["ppe_cost"]);
}

/* The standard save against a caster of a given level, for effects rolled after the caster is gone. */
private int save_at_level(int lvl, object target) {
    int need, me, bonus;

    if(lvl >= 12)     need = 15;
    else if(lvl >= 8) need = 14;
    else if(lvl >= 4) need = 13;
    else              need = 12;
    me = (int)target->query_stats("ME");
    if(me >= 26)      bonus = 3;
    else if(me >= 21) bonus = 2;
    else if(me >= 17) bonus = 1;
    else              bonus = 0;
    bonus += to_int("" + (string)target->getenv("tattoo_save_magic_bonus"));
    return random(20) + 1 + bonus >= need;
}

private string obj_name(object ob) {
    string s;

    s = (string)ob->query_short();
    if(!s || !sizeof(s)) s = (string)ob->query_name();
    return s ? s : "it";
}

/* A non-living object the caster can reach: held, or in the room. */
private object spell_object(object target, string name, string what) {
    if(!target) {
        write(capitalize(name) + " on what?  Syntax: cast " + name + " at <" + what + ">\n");
        return 0;
    }
    if(living(target)) {
        write(capitalize(name) + " only works on " + what + "s, not on the living.\n");
        return 0;
    }
    if(environment(target) != this_player() && environment(target) != environment(this_player())) {
        write("You don't see that here.\n");
        return 0;
    }
    return target;
}

/* Guide Climb (6846): skill 98% on normal climbable surfaces (daemon/rifts_skills.c query_skill_pct); the 60% for
   smooth surfaces is not built, no room here marks a surface smooth. */
private void fx_climb(object target) {
    int dur;

    if(!target) target = this_player();
    if(!living(target) || environment(target) != environment(this_player())) { write("You don't see them here.\n"); return; }
    dur = 300 * caster_level();
    target->set_property("spell_climb", time() + dur);
    call_out("end_climb", dur, target);
    if(target == this_player()) write("Your hands and feet tingle; every wall looks like a ladder.\n");
    else {
        write("You enchant " + (string)target->query_cap_name() + " to climb like a spider.\n");
        tell_object(target, "Your hands and feet tingle; every wall looks like a ladder.\n");
    }
}

void end_climb(object who) {
    if(!objectp(who)) return;
    if((int)who->query_property("spell_climb") > time()) return;
    who->remove_property("spell_climb");
    tell_object(who, "Your climbing enchantment fades.\n");
}

/* Guide Concealment (6853): one small non-living object; each viewer saves once or does not see it. Picked up,
   moved or used as a weapon, the enchantment breaks. std/Object.c query_invis() asks concealed_from(). The guide's
   size limit (14 lb) is not checked: object mass here has no known unit. */
private void fx_concealment(object target) {
    mapping c;

    if(!(target = spell_object(target, "concealment", "object"))) return;
    if(target->query_property("no get")) {
        write(capitalize(obj_name(target)) + " is too large to conceal.\n");
        refund_ppe("concealment");
        return;
    }
    c = ([ "until": time() + 300 * caster_level(), "where": environment(target),
           "level": caster_level(), "caster": this_player(), "seen": ([]) ]);
    target->set_property("spell_concealed", c);
    write("You weave a glamour over " + obj_name(target) + "; eyes will slide right past it.\n");
}

/* The invisibility test on a concealed object: 1 hides it from ob. */
int concealed_from(object item, object ob) {
    mapping c;

    if(!item) return 0;
    c = (mapping)item->query_property("spell_concealed");
    if(!mapp(c)) return 0;
    if((int)c["until"] <= time() || environment(item) != c["where"] || item->query_wielded()) {
        item->remove_property("spell_concealed");
        return 0;
    }
    if(!ob || !living(ob) || ob == c["caster"] || creatorp(ob)) return 0;
    if(undefinedp(c["seen"][ob])) c["seen"][ob] = save_at_level((int)c["level"], ob);
    return !c["seen"][ob];
}

/* Guide Fuel Flame (6937): an existing fire doubles in size. Here the fire is an ignited fire or a circle of flame
   in the room; fed, it burns its full time once more when it would have died (end_ignite_fire, end_flame_circle). */
private void fx_fuel_flame(object target) {
    object room;

    room = environment(this_player());
    if(!room || (!(int)room->query_property("fire_ignited") && !(int)room->query_property("flame_circle"))) {
        write("There is no fire here to feed.\n");
        refund_ppe("fuel flame");
        return;
    }
    room->set_property("fire_fed", (int)room->query_property("fire_fed") + 1);
    write("You pour magic into the flames and they roar up, twice their size.\n");
    say((string)this_player()->query_cap_name() + " gestures and the fire roars up, twice its size.\n");
}

/* 1 when a fed fire keeps burning: uses up one feeding. */
private int fire_fed(object room) {
    int n;

    n = (int)room->query_property("fire_fed");
    if(n < 1) return 0;
    if(n == 1) room->remove_property("fire_fed");
    else room->set_property("fire_fed", n - 1);
    return 1;
}

/* Guide Fool's Gold (7061): the object looks like gold until the spell lapses; those who save see it is not. */
private void fx_fools_gold(object target) {
    int dur;

    if(!(target = spell_object(target, "fool's gold", "object"))) return;
    dur = 300 * caster_level();
    if(!target->query_property("fools_gold_short"))
        target->set_property("fools_gold_short", obj_name(target));
    target->set_property("fools_gold", ([ "until": time() + dur, "level": caster_level() ]));
    target->set_short("a gleaming gold " + (string)target->query_name());
    call_out("end_fools_gold", dur, target);
    write("A golden sheen spreads over " + (string)target->query_property("fools_gold_short") +
          " until it looks like solid gold.\n");
    say((string)this_player()->query_cap_name() + " touches something and it turns to gleaming gold.\n");
}

void end_fools_gold(object item) {
    mapping g;
    string s;

    if(!objectp(item)) return;
    g = (mapping)item->query_property("fools_gold");
    if(mapp(g) && (int)g["until"] > time()) return;
    s = (string)item->query_property("fools_gold_short");
    if(s) item->set_short(s);
    item->remove_property("fools_gold");
    item->remove_property("fools_gold_short");
    if(living(environment(item)))
        tell_object(environment(item), "The golden sheen fades from " + s + ".\n");
    else if(environment(item))
        tell_room(environment(item), "The golden sheen fades from " + s + ".\n");
}

/* Look at fool's gold: a viewer who saves sees it is not gold. Called from look by anyone; 0 when not fool's gold. */
string fools_gold_note(object item, object viewer) {
    mapping g;

    if(!item || !viewer) return 0;
    g = (mapping)item->query_property("fools_gold");
    if(!mapp(g) || (int)g["until"] <= time()) return 0;
    if(save_at_level((int)g["level"], viewer)) return "Looking closely, you can tell it is only fool's gold.";
    return "It appears to be made of solid gold.";
}

/* Guide Ley Line Transmission (7073): a one-way message along a ley line to people on it, one per caster level;
   a psionic mind block stops it; a telepath has a 1-20% chance to sense it and 1-31% to receive it too. */
private void fx_ley_transmission(object target) {
    string text, names, msg;
    string *who;
    object *users, *got;
    object p;
    int i, sent;

    text = (string)this_player()->query_property("spell_message");
    this_player()->remove_property("spell_message");
    if(!text || sscanf(text, "%s %s", names, msg) != 2 || !sizeof(msg)) {
        write("Syntax: cast ley line transmission at <name>[,<name>...] <message>\n");
        refund_ppe("ley line transmission");
        return;
    }
    if(!(int)RIFTS_D->room_on_ley_line(environment(this_player()))) {
        write("You must stand on a ley line to send a transmission along it.\n");
        refund_ppe("ley line transmission");
        return;
    }
    who = explode(lower_case(names), ",");
    if(sizeof(who) > caster_level()) {
        write("You can reach only " + caster_level() + " " + (caster_level() == 1 ? "person" : "people") +
              " at your level.\n");
        refund_ppe("ley line transmission");
        return;
    }
    got = ({});
    for(i = 0; i < sizeof(who); i++) {
        p = find_player(who[i]);
        if(!p || !environment(p) || !(int)RIFTS_D->room_on_ley_line(environment(p))) {
            write(capitalize(who[i]) + " is not on a ley line; the message finds no one.\n");
            continue;
        }
        sent++;
        if((int)p->query_property("mind_blocked")) continue;   /* blocked and destroyed; the sender never knows */
        tell_object(p, "A voice rides the ley line into your mind, " + (string)this_player()->query_cap_name() +
                    "'s: \"" + msg + "\"\n");
        got += ({ p });
    }
    if(!sent) { refund_ppe("ley line transmission"); return; }
    write("You send your words racing along the ley line.\n");
    users = users();
    for(i = 0; i < sizeof(users); i++) {
        p = users[i];
        if(!p || p == this_player() || member_array(p, got) != -1 || !environment(p)) continue;
        if(!(int)RIFTS_D->player_knows_psionic(p, "telepathy")) continue;
        if(random(100) >= 20) continue;
        if(random(100) < 31)
            tell_object(p, "Your telepathy catches a message racing along a ley line: \"" + msg + "\"\n");
        else
            tell_object(p, "Your telepathy brushes against a message racing along a ley line.\n");
    }
}

/* Guide Seal (7103): an inanimate thing will not open, whatever the strength. Exits and containers here; from level
   4 every exit and container in the room. Syntax: cast seal at <exit or container>, or cast seal at room. */
private void seal_container(object ob, int until) {
    ob->set_property("spell_sealed", until);
}

private void seal_exit(object room, string dir, int until) {
    mapping m;

    m = (mapping)room->query_property("sealed_exits");
    if(!mapp(m)) m = ([]);
    m[dir] = until;
    room->set_property("sealed_exits", m);
}

private void fx_seal(object target) {
    object room;
    object *inv;
    string what, *dirs;
    int until, i, n;

    room = environment(this_player());
    what = (string)this_player()->query_property("spell_message");
    this_player()->remove_property("spell_message");
    until = time() + 120 * caster_level();
    if(what) what = lower_case(what);
    if(what == "room" || what == "all" || what == "everything") {
        if(caster_level() < 4) {
            write("Only at fourth level can you seal every way in and out at once.\n");
            refund_ppe("seal");
            return;
        }
        dirs = (string *)room->query_exits();
        for(i = 0; i < sizeof(dirs); i++) seal_exit(room, dirs[i], until);
        inv = all_inventory(room);
        for(i = 0, n = 0; i < sizeof(inv); i++)
            if(!living(inv[i]) && (int)inv[i]->query_can_close()) { seal_container(inv[i], until); n++; }
        write("Every way in and out of this place, and every lid, seals shut with a soft click.\n");
        say((string)this_player()->query_cap_name() + " chants, and every way out of here seals shut.\n");
        return;
    }
    if(what && member_array(what, (string *)room->query_exits()) != -1) {
        seal_exit(room, what, until);
        write("The way " + what + " seals shut. It will not yield to any strength.\n");
        say((string)this_player()->query_cap_name() + " chants, and the way " + what + " seals shut.\n");
        return;
    }
    if(target && !living(target) && (int)target->query_can_close() &&
       (environment(target) == room || environment(target) == this_player())) {
        seal_container(target, until);
        write(capitalize(obj_name(target)) + " seals shut. It will not open.\n");
        return;
    }
    write("Seal what?  Syntax: cast seal at <exit, or container>" + (caster_level() >= 4 ? ", or cast seal at room" : "") + "\n");
    refund_ppe("seal");
}

/* 1 when the exit dir of room is sealed now (std/room/exits.c). */
int exit_sealed(object room, string dir) {
    mapping m;

    if(!room || !dir) return 0;
    m = (mapping)room->query_property("sealed_exits");
    if(!mapp(m) || !m[dir]) return 0;
    if((int)m[dir] > time()) return 1;
    map_delete(m, dir);
    room->set_property("sealed_exits", m);
    return 0;
}

/* Guide Sleep (7203): food or drink becomes a sleep potion; inert after 15 minutes; whoever eats or drinks it falls
   into an enchanted sleep for 10 minutes per caster level unless they save. */
private void fx_sleep_food(object target) {
    if(!(target = spell_object(target, "sleep", "food or drink"))) return;
    if(!(int)target->query_food() && !function_exists("cmd_drink", target)) {
        write("Sleep works only on something to eat or drink.\n");
        refund_ppe("sleep");
        return;
    }
    target->set_property("sleep_potion", ([ "inert": time() + 900, "level": caster_level() ]));
    write("You whisper over " + obj_name(target) + "; it now holds a deep, enchanted sleep.\n");
}

/* Called by std/food.c and std/drink.c as someone eats or drinks item. */
void consumed(object item, object who) {
    mapping s;
    int dur;

    if(!item || !who) return;
    s = (mapping)item->query_property("sleep_potion");
    if(!mapp(s) || (int)s["inert"] <= time()) return;
    if(save_at_level((int)s["level"], who)) {
        tell_object(who, "A wave of drowsiness passes over you, and you shake it off.\n");
        return;
    }
    dur = 600 * (int)s["level"];
    who->cease_all_attacks();
    who->set_paralyzed(dur, "You are in an enchanted sleep and can do nothing.");
    tell_object(who, "Your eyes close and you sink into a deep, enchanted sleep.\n");
    if(environment(who))
        tell_room(environment(who), (string)who->query_cap_name() + " slumps over, fast asleep.\n", ({ who }));
}

/* ── guidespells3-20261211: Fingers of the Wind (guide 6925), Swim as a Fish (Superior) (guide 7223) ─────────── */

/* The wind is instant here (one push per casting); its 3 melees per level are not built. */
private void fx_fingers_wind(object target) {
    string n;

    if(!target) {
        write("Fingers of the wind at what?  Syntax: cast fingers of the wind at <person or thing>\n");
        refund_ppe("fingers of the wind");
        return;
    }
    if(environment(target) != environment(this_player()) && environment(target) != this_player() &&
       !(environment(target) && living(environment(target)) && environment(environment(target)) == environment(this_player()))) {
        write("You don't see that here.\n");
        refund_ppe("fingers of the wind");
        return;
    }
    n = living(target) ? (string)target->query_cap_name() : obj_name(target);
    if(living(target)) {
        write("A finger of wind prods " + n + " in the chest.\n");
        tell_object(target, "Something unseen taps you firmly on the chest. There is only a breath of wind.\n");
        tell_room(environment(target), "A sudden gust bumps " + n + ".\n", ({ this_player(), target }));
        return;
    }
    if(function_exists("query_lit", target) && (int)target->query_lit() && function_exists("go_dark", target)) {
        target->go_dark();
        write("A thin gust snuffs out " + n + ".\n");
        say("A sudden gust snuffs out " + n + ".\n");
        return;
    }
    if(environment(target) == environment(this_player()) && !target->query_property("no get")) {
        write("A gust knocks " + n + " over.\n");
        say("A sudden gust knocks " + n + " over.\n");
        return;
    }
    write("The wind presses against " + n + ", but it does not budge.\n");
}

/* Guide: breathe underwater, swim expertly, base skill 98%, no fatigue. The +2 to parry and dodge in water is not
   built: no room marks itself as water. Water rooms test swim_as_fish_active, as for Swim as a Fish. */
private void fx_swim_superior(object target) {
    int dur;

    if(!target) target = this_player();
    if(!living(target) || environment(target) != environment(this_player())) { write("You don't see them here.\n"); return; }
    dur = 600 * caster_level();
    target->set_property("swim_as_fish_active", 1);
    target->set_property("swim_as_fish_expires", time() + dur);
    target->set_property("swim_superior", time() + dur);
    call_out("end_swim_superior", dur, target);
    if(target != this_player()) write("You touch " + (string)target->query_cap_name() + " and the water magic takes hold.\n");
    tell_object(target, "Your lungs ache, then ease: you could breathe water now, and swim it like a seal.\n");
}

void end_swim_superior(object who) {
    if(!objectp(who) || (int)who->query_property("swim_superior") > time()) return;
    who->remove_property("swim_superior");
    if((int)who->query_property("swim_as_fish_expires") <= time()) {
        who->set_property("swim_as_fish_active", 0);
        who->set_property("swim_as_fish_expires", 0);
    }
    tell_object(who, "The water magic leaves you; you are a land creature again.\n");
}

/* Main dispatch - called by _cast.c after PPE deduction.
   target may be 0 for self/room spells. */

void apply_spell_effect(string spell_name, object target) {
    mapping sdata;
    string effect;

    sdata = query_spell(lower_case(spell_name));
    if(!sdata) return;
    effect = (string)sdata["effect"];

    switch(effect) {
    case "light":        fx_globe(target);       break;
    case "sense_evil":   fx_sense_evil(target);  break;
    case "sense_magic":  fx_sense_magic(target); break;
    case "stun":         fx_stun(target);        break;
    case "damage":       fx_damage(target);      break;
    case "heal":         fx_heal(target);        break;
    case "mark":         fx_mark(target);        break;
    case "pocket":       fx_pocket(target);      break;
    case "familiar":     fx_familiar(target);    break;
    case "windrush":     fx_windrush(target);    break;
    case "mute":         fx_mute(target);        break;
    case "befuddle":         fx_befuddle(target);         break;
    case "heavy_breathing":  fx_heavy_breathing(target);  break;
    case "float_air":        fx_float_air(target);        break;
    case "climb":            fx_climb(target);            break;   /* guidespells2-20261210 */
    case "concealment":      fx_concealment(target);      break;
    case "fuel_flame":       fx_fuel_flame(target);       break;
    case "fools_gold":       fx_fools_gold(target);       break;
    case "ley_transmission": fx_ley_transmission(target); break;
    case "seal":             fx_seal(target);             break;
    case "sleep_food":       fx_sleep_food(target);       break;
    case "fingers_wind":     fx_fingers_wind(target);     break;   /* guidespells3-20261211 */
    case "swim_superior":    fx_swim_superior(target);    break;
    case "paralysis_lesser": fx_paralysis_lesser(target); break;
    case "resist_fire":      fx_resist_fire(target);      break;
    case "blind_spell":      fx_blind_spell(target);      break;
    case "trance":           fx_trance(target);           break;
    case "superhuman_speed": fx_superhuman_speed(target); break;
    case "swimasafish":  fx_swimasafish(target); break;
    case "superhuman_strength": fx_superhuman_strength(target); break;   /* magic1-20261202 */
    case "negate_poison":       fx_negate_poison(target);       break;   /* magic1-20261202 */
    case "smoke":        fx_smoke(target);       break;
    case "blind":        fx_blind(target);       break;
    case "levitate":     fx_levitate(target);    break;
    case "net":          fx_net(target);         break;
    case "chameleon":    fx_chameleon(target);   break;
    case "fear":         fx_fear(target);        break;
    case "see_aura":     fx_see_aura(target);    break;
    case "impervious_fire": fx_impervious_fire(target); break;
    case "impervious_cold": fx_impervious_cold(target); break;
    case "breath_of_life": fx_breath_of_life(target); break;
    case "exorcism":     fx_exorcism(target);    break;
    case "heavy_darkness": fx_heavy_darkness(target); break;
    case "words_truth":  fx_words_truth(target); break;
    case "see_invisible_spell": fx_see_invisible_spell(target); break;
    case "animate_dead": fx_animate_dead(target); break;
    case "constrain_being": fx_constrain_being(target); break;
    case "astral_projection": fx_astral_projection(target); break;
    case "detect_concealment": fx_detect_concealment(target); break;
    case "mend_wounds":      fx_mend_wounds(target);      break;
    case "sense_danger":     fx_sense_danger(target);     break;
    case "mystic_alarm":     fx_mystic_alarm(target);     break;
    case "slow_movement":    fx_slow_movement(target);    break;
    case "detect_poison":    fx_detect_poison(target);    break;
    case "death_trance":     fx_death_trance(target);     break;
    case "globe_silence":    fx_globe_silence(target);    break;
    case "burn":             fx_burn(target);             break;
    case "cure_disorders":   fx_cure_disorders(target);   break;
    case "charismatic_aura": fx_charismatic_aura(target); break;
    case "repel_animals":    fx_repel_animals(target);    break;
    case "cleanse":          fx_cleanse(target);          break;
    case "luck_curse":       fx_luck_curse(target);       break;
    case "wall_of_light":    fx_wall_of_light(target);    break;
    case "wisps_confusion":  fx_wisps_confusion(target);  break;
    case "fireball":     fx_fireball(target);    break;
    case "adhesion":     fx_adhesion(target);    break;
    case "invisible":    fx_invisible(target);   break;
    case "firebolt":     fx_firebolt(target);    break;
    case "tongues":      fx_tongues(target);     break;
    case "ithan_armor":  fx_ithan_armor(target); break;
    case "flame_circle":       fx_flame_circle(target);      break;
    case "spell_tk":           fx_spell_tk(target);          break;
    case "energy_field":       fx_energy_field(target);      break;
    case "ignite_fire":        fx_ignite_fire(target);       break;
    case "multiple_image":     fx_multiple_image(target);    break;
    case "shadow_meld":        fx_shadow_meld(target);       break;
    case "mask_deceit":        fx_mask_deceit(target);       break;
    case "domination":         fx_domination(target);        break;
    case "escape_spell":       fx_escape_spell(target);      break;
    case "fly_spell":          fx_fly_spell(target);         break;
    case "horrific_illusion":  fx_horrific_illusion(target); break;
    case "impervious_energy":  fx_impervious_energy(target); break;
    case "metamorphosis":      fx_metamorphosis(target);     break;
    case "call_lightning":     fx_call_lightning(target);    break;
    case "freeze_spell":       fx_freeze_spell(target);      break;
    case "negate_mechanics":   fx_negate_mechanics(target);  break;
    case "restoration_spell":  fx_restoration_spell(target); break;
    case "shadow_bolt":        fx_shadow_bolt(target);       break;
    case "time_slip":          fx_time_slip(target);         break;
    case "cloud_of_fear":      fx_cloud_of_fear(target);     break;
    case "dispel_barrier":     fx_dispel_barrier(target);    break;
    case "invincible_armor":   fx_invincible_armor(target);  break;
    case "mystic_portal":      fx_mystic_portal(target);     break;
    case "protection_circle":  fx_protection_circle(target); break;
    case "energy_drain":       fx_energy_drain(target);      break;
    case "eyes_of_thoth":      fx_eyes_of_thoth(target);     break;
    case "locate_spell":       fx_locate_spell(target);      break;
    case "mass_confusion":     fx_mass_confusion(target);    break;
    case "negate_magic":       fx_negate_magic(target);      break;
    case "rift_walk":          fx_rift_walk(target);         break;
    case "meta_superior":      fx_meta_superior(target);     break;
    case "create_zombie":      fx_create_zombie(target);     break;
    case "amulet_spell":       fx_amulet_spell(target);      break;
    case "summon_fog":         fx_summon_fog(target);        break;
    case "teleport_spell":     fx_teleport_spell(target);    break;
    case "energy_disruption":  fx_energy_disruption(target); break;
    case "life_drain":         fx_life_drain(target);        break;
    case "circle_superior":    fx_circle_superior(target);   break;
    case "create_scroll":      fx_create_scroll(target);     break;
    case "fly_eagle":          fx_fly_eagle(target);         break;
    case "turn_dead_sup":      fx_turn_dead_sup(target);     break;
    case "impervious_mdce":    fx_impervious_mdce(target);   break;
    case "dim_envelope":       fx_dim_envelope(target);      break;
    case "soul_drain":         fx_soul_drain(target);        break;
    case "mystic_fulcrum":     fx_mystic_fulcrum(target);    break;
    case "animate_object":     fx_animate_object(target);    break;
    case "anti_magic_cloud":   fx_anti_magic_cloud(target);  break;
    case "rift_dim_pocket":    fx_rift_dim_pocket(target);   break;
    case "resurrection_spell": fx_resurrection_spell(target);break;
    case "create_rift":        fx_create_rift(target);       break;
    case "time_hole":          fx_time_hole(target);         break;
    case "close_rift":         fx_close_rift(target);        break;
    case "create_golem":       fx_create_golem(target);      break;
    case "calling_spell":      fx_calling_spell(target);     break;
    case "dim_lock":           fx_dim_lock(target);          break;
    case "re_animation":       fx_re_animation(target);      break;
    case "power_word_kill":    fx_power_word_kill(target);   break;
    case "create_magic_weapon":fx_create_magic_weapon(target);break;
    case "conjure_elemental":  fx_conjure_elemental(target); break;
    case "seal_rift":          fx_seal_rift(target);         break;
    case "wish_spell":         fx_wish_spell(target);        break;
    case "time_warp_age":      fx_time_warp_age(target);     break;
    case "rift_to_oblivion":   fx_rift_to_oblivion(target);  break;
    case "supreme_being":      fx_supreme_being(target);     break;
    }
}

/* ── Utility: list all known spell names for _spells.c ────────────────────── */

string *query_all_spells() {
    return ({
        "globe of daylight", "sense evil", "sense magic",
        "thunderclap", "energy bolt", "heal wounds",
        "light target", "dimensional pocket", "call familiar",
        "windrush", "swimasafish",
        "cloud of smoke", "blinding flash", "levitation", "magic net", "mute",
        "befuddle", "heavy breathing", "float in air", "paralysis lesser", "resist fire",
        "blind", "trance", "superhuman speed",
        "chameleon", "fear", "see aura",
        "impervious to fire", "impervious to cold", "breath of life",
        "exorcism", "heavy darkness", "words of truth",
        "see invisible", "animate dead", "constrain being",
        "astral projection", "detect concealment",
        "mend wounds", "sense danger", "mystic alarm", "slow movement",
        "detect poison", "death trance", "globe of silence", "burn",
        "cure disorders", "charismatic aura", "repel animals", "cleanse",
        "luck curse", "wall of light", "wisps of confusion",
        "fire ball", "carpet of adhesion", "invisibility simple",
        "fire bolt", "tongues", "armor of ithan", "circle of flame", "telekinesis",
        "energy field", "ignite fire", "multiple image",
        "shadow meld", "mask of deceit",
        "domination", "escape", "fly",
        "horrific illusion", "impervious to energy", "metamorphosis animal",
        "call lightning", "freeze", "negate mechanics",
        "restoration", "shadow bolt", "time slip",
        "cloud of fear", "dispel magic barrier", "invincible armor",
        "mystic portal", "protection circle simple",
        "energy drain", "eyes of thoth", "locate",
        "mass confusion", "negate magic", "rift walk",
        "metamorphosis superior", "create zombie", "amulet",
        "summon fog", "teleport", "energy disruption",
        "life drain", "circle of protection superior",
        "create magic scroll", "fly as eagle",
        "turn dead superior", "impervious to magic energy",
        "dimensional envelope", "soul drain", "mystic fulcrum",
        "animate object", "anti magic cloud",
        "rift dimensional pocket", "resurrection", "create rift", "time hole",
        "close rift", "create golem", "calling", "dimensional lock", "re animation",
        "power word kill", "create magic weapon", "conjure elemental", "seal rift",
        "wish", "time warp age", "rift to oblivion", "supreme being summoning",
        "superhuman strength", "negate poison",
        "climb", "concealment", "fuel flame", "fool's gold", "ley line transmission", "seal", "sleep",
        "fingers of the wind", "swim as a fish superior"
    });
}

private void write_spell_line(string name, mapping sdata, string tag, int verbose) {
    string alias;
    string label;

    alias = query_spell_alias_hint(name);
    /* casting-20261127: the one-word form first, then the full name */
    label = sprintf("%-22s %s", (string)"/daemon/magic_words_d"->one_word(name), capitalize(name));
    if(alias && sizeof(alias))
        label += " (" + alias + ")";
    if(verbose && sdata)
        write(sprintf("  %-46s PPE %-3d  %s  %s",
            label, (int)sdata["ppe_cost"], tag, (string)sdata["desc"]));
    else if(sdata)
        write(sprintf("  %-46s PPE %-3d  %s",
            label, (int)sdata["ppe_cost"], tag));
    else
        write(sprintf("  %-46s  %s", label, tag));
}

#define LIST_COLUMNS 4

private void write_spell_group(string *names, int verbose) {
    string spell;
    mapping sdata;
    string *labels;
    int i;

    if(!names || !sizeof(names)) {
        write("  (none)");
        return;
    }
    if(verbose) {
        for(i = 0; i < sizeof(names); i++) {
            spell = names[i];
            sdata = query_spell(spell);
            write_spell_line(spell, sdata, "", 1);
        }
        return;
    }
    labels = ({});
    /* casting-20261127: list the one-word form, never truncated */
    for(i = 0; i < sizeof(names); i++)
        labels += ({ (string)"/daemon/magic_words_d"->one_word(names[i]) });
    write((string)"/daemon/magic_words_d"->columns(labels));
}

void write_spell_list(object pl, string mode) {
    string known;
    string *known_list;
    string *race_grants;
    string *occ_grants;
    string *section;
    string race;
    string occ;
    string spell;
    int i;
    int verbose;
    int show_all;

    if(!pl) return;
    verbose = (mode == "verbose");
    show_all = (mode == "all" || mode == "verbose");
    race = lower_case((string)pl->query_race());
    occ = lower_case((string)pl->getenv("rifts_occ"));
    if(!occ) occ = "none";

    write("=== KNOWN SPELLS ===");
    write(sprintf("PPE: %d / %d",
        (int)pl->query_stats("PPE"), (int)pl->query_stats("max_PPE")));
    write(repeat_string("-", 60));

    if(race == "godling" && !show_all) {
        known_list = query_all_spells();
        write("[Master] Godling: full spell spectrum (" +
            sizeof(known_list) + " powers)");
        write("  Type 'spells all' for the grouped list.");
        write("  Type 'spells verbose' for descriptions.");
        write(repeat_string("-", 60));
        write("Type a spell as one word: armorofithan [<target>]"); write("Or: cast <spell> [at <target>]"); write("If a spell word is one of your commands, add spell: flyspell");
        return;
    }

    if(race == "godling")
        known_list = query_all_spells();
    else {
        known = (string)pl->getenv("known_spells");
        if(!known || !sizeof(known)) {
            write("  You know no spells.");
            write(repeat_string("-", 60));
            write("Type a spell as one word: armorofithan [<target>]"); write("Or: cast <spell> [at <target>]"); write("If a spell word is one of your commands, add spell: flyspell");
            return;
        }
        known_list = explode(known, ";");
    }

    race_grants = (string *)RIFTS_START_D->query_race_spell_grant(race);
    occ_grants = (string *)RIFTS_START_D->query_occ_spell_grant(occ);

    if(race == "godling") {
        write("[Master]");
        write_spell_group(known_list, verbose);
        write(repeat_string("-", 60));
        write("Type a spell as one word: armorofithan [<target>]"); write("Or: cast <spell> [at <target>]"); write("If a spell word is one of your commands, add spell: flyspell");
        return;
    }

    write("[Race]");
    section = ({});
    for(i = 0; i < sizeof(known_list); i++) {
        spell = known_list[i];
        if(!spell || !sizeof(spell)) continue;
        if(member_array(spell, race_grants) == -1) continue;
        section += ({ spell });
    }
    write_spell_group(section, verbose);

    write("[OCC]");
    section = ({});
    for(i = 0; i < sizeof(known_list); i++) {
        spell = known_list[i];
        if(!spell || !sizeof(spell)) continue;
        if(member_array(spell, race_grants) != -1) continue;
        if(member_array(spell, occ_grants) == -1) continue;
        section += ({ spell });
    }
    write_spell_group(section, verbose);

    write("[Learned]");
    section = ({});
    for(i = 0; i < sizeof(known_list); i++) {
        spell = known_list[i];
        if(!spell || !sizeof(spell)) continue;
        if(member_array(spell, race_grants) != -1) continue;
        if(member_array(spell, occ_grants) != -1) continue;
        section += ({ spell });
    }
    write_spell_group(section, verbose);

    write(repeat_string("-", 60));
    write("Type a spell as one word: armorofithan [<target>]"); write("Or: cast <spell> [at <target>]"); write("If a spell word is one of your commands, add spell: flyspell");
}
