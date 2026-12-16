// /domains/adm/wiz_tools/mailbox.c
// Wizard skill-request mailbox. Clone in wizard workrooms.
// Reads pending requests through SKILL_REQUEST_D (saved in
// /daemon/save/skill_request_d.o; changed 2026-11-13 from loose files in
// /secure/save/skill_requests/, which players could never write).

#include <std.h>
#include <daemons.h>

inherit "/std/storage";

private int count_requests();

void create() {
    ::create();
    set_name("mailbox");
    set_id( ({ "mailbox", "wizard mailbox", "request mailbox" }) );
    set_short("a wizard's request mailbox");
    set_long(
        "A solid box mounted to the wall. A small indicator light shows\n"
        "the number of pending skill requests waiting inside.\n"
        "Type 'read mailbox' to list them, 'take request' to pull the oldest.\n"
        "Type 'look in mailbox' for the welcome letter.\n"
    );
    set_mass(500);
    set_value(0);
    set_property("no_drop", 1);
    set_property("no_get", 1);
    set_max_encumbrance(5000);
}

void reset() {
    object letter;

    ::reset();
    letter = present("welcome letter", this_object());
    if(!letter)
        letter = present("welcome mail", this_object());
    if(!letter) {
        letter = clone_object("/domains/adm/wiz_tools/mailbox_welcome");
        if(letter) letter->move(this_object());
    }
}

private int count_requests() {
    return sizeof((string *)SKILL_REQUEST_D->query_request_names());
}

void init() {
    ::init();
    if(!creatorp(this_player())) return;
    add_action("cmd_read_mailbox", "read");
    add_action("cmd_take_request", "take");
    add_action("cmd_empty_mailbox", "empty");
}

int cmd_read_mailbox(string str) {
    string *names;
    mapping req;
    int i, age_mins;

    if(!str || strsrch(lower_case(str), "mailbox") == -1) return 0;
    if(!creatorp(this_player())) {
        write("You cannot use the mailbox.\n");
        return 1;
    }

    names = (string *)SKILL_REQUEST_D->query_request_names();
    if(!sizeof(names)) {
        write("No pending skill requests.\n"
              "Type 'look in mailbox' for the welcome letter.\n");
        return 1;
    }

    write("=== Pending Skill Requests (" + sizeof(names) + ") ===\n");
    for(i = 0; i < sizeof(names); i++) {
        req = (mapping)SKILL_REQUEST_D->get_request(names[i]);
        if(!req) continue;
        age_mins = (time() - (int)req["time"]) / 60;
        write(sprintf("  %d. %-16s  \"%s\"  (%d min ago)\n",
            i + 1, capitalize(names[i]), (string)req["text"], age_mins));
    }
    write("Use 'take request' to pull the oldest one.\n");
    return 1;
}

int cmd_take_request(string str) {
    string *names;
    mapping req;
    object slip;

    if(!str || lower_case(str) != "request") return 0;
    if(!creatorp(this_player())) {
        write("You cannot use the mailbox.\n");
        return 1;
    }

    names = (string *)SKILL_REQUEST_D->query_request_names();
    if(!sizeof(names)) {
        write("The mailbox is empty.\n");
        return 1;
    }
    req = (mapping)SKILL_REQUEST_D->get_request(names[0]);
    if(!req) {
        write("Error reading request.\n");
        return 1;
    }

    slip = clone_object("/domains/adm/wiz_tools/skill_slip");
    if(!slip) {
        write("Error creating request slip.\n");
        return 1;
    }
    slip->set_property("req_player", names[0]);
    slip->set_property("req_text",   (string)req["text"]);
    slip->set_property("req_time",   (int)req["time"]);
    slip->move(this_player());

    SKILL_REQUEST_D->clear_request(names[0]);
    write("You take a skill request slip from the mailbox.\n");
    tell_room(environment(this_player()),
        (string)this_player()->query_cap_name() +
        " takes a slip from the mailbox.\n",
        ({ this_player() }));
    return 1;
}

int cmd_empty_mailbox(string str) {
    string role;
    int n;

    if(!str || lower_case(str) != "mailbox") return 0;
    role = (string)this_player()->getenv("wiz_role");
    if(role != "admin" && !archp(this_player())) {
        write("Only admins can empty the mailbox.\n");
        return 1;
    }

    n = (int)SKILL_REQUEST_D->clear_all_requests();
    if(!n) {
        write("The mailbox is already empty.\n");
        return 1;
    }
    write("Mailbox emptied. " + n + " request(s) cleared.\n");
    return 1;
}

string query_short() {
    int n;
    n = count_requests();
    if(n > 0)
        return "a wizard's request mailbox [" + n + " pending]";
    return "a wizard's request mailbox";
}
