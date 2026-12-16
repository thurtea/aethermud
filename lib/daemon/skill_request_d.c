// /daemon/skill_request_d.c
// Stores pending skill requests from players for RP wizard review.
// Each player can have one pending request at a time.
//
// 2026-11-13: requests now persist across reboots in
// /daemon/save/skill_request_d.o (before, they lived only in memory and
// the offline fallback in _skillrequest.c could not write its file).
// The wizard mailbox and rp_skill_tool both read through this daemon.

#include <dirs.h>
#include <security.h>

inherit "/secure/std/daemon";

#define SAVE_FILE (DIR_DAEMONS_SAVE + "/skill_request_d")

private mapping __requests;

private void save_data() {
    unguarded((: save_object, SAVE_FILE :));
}

void create() {
    __requests = ([]);
    if(file_size(SAVE_FILE + ".o") > 0)
        unguarded((: restore_object, SAVE_FILE :));
    if(!mapp(__requests)) __requests = ([]);
}

// Store a request. Replaces any existing request from this player.
void submit_request(object player, string request_text) {
    string pname;
    if(!player || !request_text || !sizeof(request_text)) return;
    pname = (string)player->query_name();
    __requests[pname] = ([
        "text":      request_text,
        "time":      time(),
        "cap_name":  (string)player->query_cap_name()
    ]);
    save_data();
}

// Returns a mapping of all pending requests: player_name -> data
mapping get_all_requests() {
    return __requests + ([]);
}

// Player names of pending requests, oldest first.
string *query_request_names() {
    string *names;
    int i, j;
    string tmp;

    names = keys(__requests);
    for(i = 0; i < sizeof(names); i++)
        for(j = i + 1; j < sizeof(names); j++)
            if((int)__requests[names[j]]["time"] <
               (int)__requests[names[i]]["time"]) {
                tmp = names[i]; names[i] = names[j]; names[j] = tmp;
            }
    return names;
}

// Returns one player's request data mapping, or 0 if none.
mapping get_request(string player_name) {
    if(!player_name) return 0;
    return __requests[player_name];
}

// Removes a player's request after it is processed.
void clear_request(string player_name) {
    if(!player_name) return;
    map_delete(__requests, player_name);
    save_data();
}

// Removes every pending request.
int clear_all_requests() {
    int n;
    n = sizeof(__requests);
    __requests = ([]);
    save_data();
    return n;
}
