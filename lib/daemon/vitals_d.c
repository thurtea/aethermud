/* /daemon/vitals_d.c
   vitals-20261127: the one source for a character's vital stats, used by
   the prompt (${status}, ${body}, ${ppe}, ${isp} in std/user/nmsh.c) and by
   the HEALTH section of 'score', so the two can never disagree.

   Body rule (unchanged from prompt-20261122 and score): an MDC-bodied
   character shows MDC; a legacy save with only SDC set shows that SDC as
   MDC. Everyone else shows HP and SDC. PPE and ISP are always shown, even
   at 0/0. Values come from query_stats(), the stats combat uses. This file
   never changes a value; it only reads. */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

#define VD_RIFTS_D "/daemon/rifts"

private int st(object who, string k) {
    return (int)who->query_stats(k);
}

int is_mdc_being(object who) {
    string env_mdc, race;

    if(!objectp(who)) return 0;
    if(st(who, "is_MDC") == 1) return 1;
    if((int)who->query_property("rifts_mdc_race") == 1) return 1;
    env_mdc = (string)who->getenv("rifts_mdc_race");
    if(stringp(env_mdc) && env_mdc != "" && to_int(env_mdc) == 1) return 1;
    race = (string)who->query_race();
    if(stringp(race) && (int)VD_RIFTS_D->is_mdc_race(race)) return 1;
    return 0;
}

/* ({ ({ label, cur, max }), ... }) for the body: MDC, or HP then SDC. */
mixed *body_rows(object who) {
    int cur, mx;

    if(!objectp(who)) return ({});
    if(is_mdc_being(who)) {
        cur = st(who, "MDC");
        mx = st(who, "max_MDC");
        if(mx == 0 && st(who, "max_SDC") > 0) {
            cur = st(who, "SDC");
            mx = st(who, "max_SDC");
        }
        return ({ ({ "MDC", cur, mx }) });
    }
    return ({ ({ "HP", st(who, "rifts_hp"), st(who, "max_rifts_hp") }),
              ({ "SDC", st(who, "SDC"), st(who, "max_SDC") }) });
}

/* ({ label, cur, max }) for "PPE" or "ISP"; always returned. */
mixed *pool_row(object who, string k) {
    if(!objectp(who)) return ({ k, 0, 0 });
    return ({ k, st(who, k), st(who, "max_" + k) });
}

/* Every vital row in display order: body, then PPE, then ISP. */
mixed *vital_rows(object who) {
    return body_rows(who) + ({ pool_row(who, "PPE"), pool_row(who, "ISP") });
}

private string row_text(mixed *r) {
    return sprintf("%s %d/%d", r[0], r[1], r[2]);
}

private string rows_text(mixed *rows) {
    string *out;
    int i;

    out = ({});
    for(i = 0; i < sizeof(rows); i++) out += ({ row_text(rows[i]) });
    return implode(out, " ");
}

string body_text(object who) { return rows_text(body_rows(who)); }
string pool_text(object who, string k) { return row_text(pool_row(who, k)); }

/* "[MDC 5000/5000 PPE 0/0 ISP 0/0]" or "[HP 30/30 SDC 40/40 PPE 0/0 ISP 0/0]" */
string status_text(object who) {
    return "[" + rows_text(vital_rows(who)) + "]";
}
