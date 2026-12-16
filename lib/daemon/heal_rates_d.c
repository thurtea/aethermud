/* /daemon/heal_rates_d.c
   defaults1-20261201 (owner decision C3, 2026-12-01): the one table of Rifts healing over time.
   PLACEHOLDER, not recreated from RiftsMUD 2.1. The owner's recollection gives only the order (Juicer fast, dragon
   slower, human slow); the numbers are the ones std/user.c rifts_hp_regen_tick() already used before this batch,
   moved here unchanged so the owner can adjust them in one place.

   Each row: ({ seconds between ticks, ({ ({ pool, dice, sides, bonus }), ... }) }).
   On a tick out of combat, the FIRST pool in the row's list that has a maximum above 0 and is below it is healed by
   dice d sides + bonus (an MDC pool is only healed while it is above 0, as before). Rows are chosen in this order:
     dragon        the race name contains "dragon"
     regeneration  the race has the "regeneration" flag (daemon/rifts.c)
     juicer        OCC juicer, ninja juicer, delphi juicer or hyperion juicer
     cyber-knight  OCC cyber-knight
     default       everyone else */

#define ROWS ([ \
    "dragon":       ({ 600,  ({ ({ "MDC", 0, 0, 1 }) }) }), \
    "regeneration": ({ 300,  ({ ({ "MDC", 2, 6, -1 }), ({ "SDC", 1, 4, 1 }), ({ "rifts_hp", 1, 4, 1 }) }) }), \
    "juicer":       ({ 120,  ({ ({ "SDC", 0, 0, 1 }), ({ "rifts_hp", 0, 0, 1 }) }) }), \
    "cyber-knight": ({ 900,  ({ ({ "rifts_hp", 0, 0, 1 }) }) }), \
    "default":      ({ 1800, ({ ({ "rifts_hp", 0, 0, 1 }) }) }) ])

string query_row_name(string race, string occ, int regeneration) {
    if(!race) race = "";
    if(!occ) occ = "";
    race = lower_case(race);
    occ = lower_case(occ);
    if(strsrch(race, "dragon") != -1) return "dragon";
    if(regeneration) return "regeneration";
    if(occ == "juicer" || occ == "ninja juicer" || occ == "delphi juicer" || occ == "hyperion juicer")
        return "juicer";
    if(occ == "cyber-knight") return "cyber-knight";
    return "default";
}

mixed *query_row(string name) {
    mapping rows;

    rows = ROWS;
    if(!name || !rows[name]) return rows["default"];
    return rows[name];
}

string *query_row_names() { return keys(ROWS); }

int roll(int dice, int sides, int bonus) {
    int i, n;

    n = bonus;
    for(i = 0; i < dice; i++) n += random(sides) + 1;
    return n;
}

/* One tick for a living with Rifts pools. Returns the delay to the next tick. Heals nothing in combat. */
int heal_tick(object who, string race, string occ, int regeneration, int in_combat) {
    mixed *row, *pools;
    string pool;
    int i, cur, max, amt;

    row = query_row(query_row_name(race, occ, regeneration));
    if(!who || in_combat) return row[0];
    pools = row[1];
    for(i = 0; i < sizeof(pools); i++) {
        pool = pools[i][0];
        cur = (int)who->query_stats(pool);
        max = (int)who->query_stats("max_" + pool);
        if(max <= 0 || cur >= max) continue;
        if(pool == "MDC" && cur <= 0) continue;
        amt = roll(pools[i][1], pools[i][2], pools[i][3]);
        if(amt < 1) amt = 1;
        who->set_stats(pool, cur + amt);
        break;
    }
    return row[0];
}
