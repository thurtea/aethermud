/* /cmds/mortal/_testchar.c
   testchar-20261126: staff test characters (see /daemon/testchar_d.c).
     testchar                     your designation (staff) or your mark (mortal)
     testchar designate <name>    staff: ask <name> to become your test character
     testchar accept <wizard>     the test character confirms, logged in as itself
     testchar presets             staff: list presets
     testchar apply <preset>      staff: apply a preset to your test character
     testchar clear               staff: end the designation */
#include <std.h>
inherit DAEMON;

#define TCD "/daemon/testchar_d"

void help();

int cmd_testchar(string str) {
    string sub, arg, ch, *k;
    mapping p;
    int i;

    if(!str || !sizeof(str)) {
        if(creatorp(this_player())) {
            ch = (string)TCD->query_test_char((string)this_player()->query_name());
            write(ch ? "Your test character is " + capitalize(ch) + ".\n" : "You have no test character. See: help testchar\n");
        } else {
            ch = (string)this_player()->getenv("test_character_of");
            write(ch ? "You are " + capitalize(ch) + "'s test character.\n" : "You are not a test character.\n");
        }
        return 1;
    }
    if(sscanf(str, "%s %s", sub, arg) != 2) { sub = str; arg = ""; }
    switch(sub) {
    case "accept":
        write((string)TCD->accept(this_player(), arg) + "\n"); return 1;
    case "designate":
        write((string)TCD->designate(this_player(), arg) + "\n"); return 1;
    case "clear":
        write((string)TCD->clear_designation(this_player()) + "\n"); return 1;
    case "apply":
        write((string)TCD->apply_preset(this_player(), arg) + "\n"); return 1;
    case "presets":
        if(!creatorp(this_player())) { write("Only staff can use presets.\n"); return 1; }
        p = (mapping)TCD->query_presets(); k = sort_array(keys(p), 1);
        for(i = 0; i < sizeof(k); i++)
            write(sprintf("%-12s race %s, OCC %s, level %d\n", k[i], p[k[i]]["race"], p[k[i]]["occ"], p[k[i]]["level"]));
        return 1;
    }
    help();
    return 1;
}

void help() {
    write("Syntax: testchar [designate <name> | accept <wizard> | presets | apply <preset> | clear]\n\n"
          "Staff test characters. A wizard designates one of their own mortal characters:\n"
          "  1. staff: testchar designate <name>   (the character must be online)\n"
          "  2. that character, logged in as itself: testchar accept <wizard>\n"
          "Then 'testchar apply <preset>' sets its race, OCC, level, skills and items with the\n"
          "existing staff commands. It never touches any other character. To start over,\n"
          "an admin uses playerwipe on the test character and you create it again.\n");
}
