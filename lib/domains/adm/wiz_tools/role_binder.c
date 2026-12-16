/* /domains/adm/wiz_tools/role_binder.c
   workroomrp-20261210: the role binder of a staff workroom. 'read binder' shows the role's staff handbook page,
   /doc/handbook/<binder_role>, an in-game copy of staff-handbook/roles/<role>.md. Set property "binder_role"
   (roleplay first; the other roles follow one batch each). Quick reference: read book. Full help: help <role>
   *wizard staff.
*/

#include <std.h>

inherit OBJECT;

void create() {
    ::create();
    set_name("role binder");
    set_id( ({ "binder", "role binder", "handbook binder" }) );
    set_short("a role handbook binder");
    set_long(
        "A thick binder of instructions for this staff role: tools, requests and "
        "what to read in game. Type 'read binder'.\n"
    );
    set_mass(50);
    set_value(0);
}

void init() {
    ::init();
    add_action("cmd_read_binder", "read");
}

int cmd_read_binder(string str) {
    string role, text;

    if(!str || strsrch(lower_case(str), "binder") == -1) return 0;
    role = (string)query_property("binder_role");
    if(!role || !sizeof(role) || strsrch(role, "/") != -1 || strsrch(role, ".") != -1) {
        write("The binder is empty.\n");
        return 1;
    }
    text = read_file("/doc/handbook/" + role);
    if(!text || !sizeof(text)) {
        write("The binder is empty.\n");
        return 1;
    }
    this_player()->more(explode(text, "\n"));
    return 1;
}
