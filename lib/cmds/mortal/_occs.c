/* /cmds/mortal/_occs.c
   occview-20261207 (owner decision 2026-12-07): lists the Occupational Character Classes this character could be
   granted now: the OCCs its Race/RCC allows whose attribute requirements it meets (daemon/occ.c
   query_qualifying_occs). Sunaj Assassin is never listed. OCCs are granted by a wizard in play; creation has no OCC
   step. Syntax: occs */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

int cmd_occs(string str) {
    object tp;
    string race;
    string occ;
    string *list;
    int i;

    tp = this_player();
    if(!tp) return 0;
    race = (string)tp->query_race();
    if(!race || !(int)RIFTS_D->is_rifts_race(race)) {
        write("Only Rifts characters take an Occupational Character Class.");
        return 1;
    }
    occ = (string)tp->getenv("rifts_occ");
    if(occ && sizeof(occ) && lower_case(occ) != "none") {
        write("Your Occupational Character Class: " + capitalize(occ) + ".");
        return 1;
    }
    if(!(int)OCC_D->query_occ_eligible(race)) {
        write("Your Race/RCC (" + capitalize(race) + ") does not take an Occupational Character Class.");
        return 1;
    }
    list = (string *)OCC_D->query_qualifying_occs(tp);
    if(!list || !sizeof(list)) {
        write("Your Race/RCC can take an Occupational Character Class, but your attributes do not meet the "
              "requirements of any of them.");
    } else {
        for(i = 0; i < sizeof(list); i++) list[i] = capitalize(list[i]);
        write("Occupational Character Classes you qualify for (" + sizeof(list) + "):");
        write(format_page(list, 3));
        write("Type help <occ name> to read about one.");
    }
    write("To request an OCC, ask a wizard with tell: tell <wizard> <your request>. Type who to see who is on.");
    return 1;
}

void help() {
    write("Syntax: occs\n\n"
          "Lists the Occupational Character Classes (OCCs) you could be granted now: the OCCs your Race/RCC allows\n"
          "whose attribute requirements you meet. OCCs are granted by a wizard in play; ask one with tell.\n"
          "See also: help occs, tell, who\n");
}
