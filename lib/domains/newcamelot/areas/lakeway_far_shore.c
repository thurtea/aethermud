/* /domains/newcamelot/areas/lakeway_far_shore.c
   Far bank of the wide lake.
   lakeway-20261127 (owner request 2026-11-27): path northeast of the armoury to a swimmable lake. */

#include <std.h>
#include <daemons.h>

inherit ROOM;

int do_swim(string str);

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("Far Bank of the Lake");
    set_long(
        "A low, quiet bank on the far side of the lake. Willows trail\n"
        "their branches in the water. The shore you came from lies across\n"
        "the lake to the west. A narrow track leads northwest around it."
    );
    set_exits( ([
        "northwest" : "/domains/newcamelot/areas/lakeway_north_bank"
    ]) );
    set_listen("default",
        "Willow leaves stirring. Water against the bank.");
    set_smell("default",
        "Wet grass and lake water.");
    set_items( ([
        "lake" : "The lake stretches back to the west. You could swim back, or walk around by the track.",
        "track" : "A narrow track leading northwest along the water's edge.",
        "willows" : "Old willows leaning out over the water.",
        "bank" : "Soft grass and mud at the water's edge."
    ]) );
}

void init() {
    ::init();
    add_action("do_swim", "swim");
}

/* Same rule as forest_lake.c do_swim (domains/newcamelot/areas/forest_lake.c:45-106):
   Swim as a Fish active always crosses, swimming 40+ always crosses,
   swimming 1-39 rolls d100 against the skill (fail costs 1d6 HP), 0 refuses. */
int do_swim(string str) {
    object player;
    int swim_pct;
    int roll;

    if(!str || (strsrch(lower_case(str), "lake") == -1 &&
                strsrch(lower_case(str), "back") == -1 &&
                strsrch(lower_case(str), "across") == -1))
        return 0;

    player = this_player();

    if((int)player->query_property("swim_as_fish_active")) {
        tell_object(player,
            "You slip into the water and swim back across with ease.\n");
        tell_room(this_object(),
            (string)player->query_cap_name() +
            " slips into the lake and swims away to the west.\n",
            ({ player }));
        player->move("/domains/newcamelot/areas/lakeway_shore");
        return 1;
    }

    swim_pct = (int)RIFTS_SKILLS_D->query_skill_percent(player, "swimming");

    if(swim_pct >= 40) {
        tell_object(player,
            "You slip into the water and swim back across.\n");
        tell_room(this_object(),
            (string)player->query_cap_name() +
            " slips into the lake and swims away to the west.\n",
            ({ player }));
        player->move("/domains/newcamelot/areas/lakeway_shore");
        return 1;
    }

    if(swim_pct >= 1) {
        roll = random(100) + 1;
        if(roll <= swim_pct) {
            tell_object(player,
                "You struggle back across the lake and crawl onto the shore.\n");
            tell_room(this_object(),
                (string)player->query_cap_name() +
                " struggles out across the lake.\n",
                ({ player }));
            player->move("/domains/newcamelot/areas/lakeway_shore");
        } else {
            player->add_hp( -(random(6) + 1) );
            tell_object(player,
                "You flounder in the cold water and are forced back to the bank,\n"
                "coughing and soaked.\n");
            tell_room(this_object(),
                (string)player->query_cap_name() +
                " flounders in the water and splashes back to the bank.\n",
                ({ player }));
        }
        return 1;
    }

    tell_object(player,
        "You would need to know how to swim to cross the lake.\n");
    return 1;
}
