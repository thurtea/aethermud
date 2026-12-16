/* /domains/newcamelot/areas/lakeway_shore.c
   End of the eastern path, at the lake shore.
   lakeway-20261127 (owner request 2026-11-27): path northeast of the armoury to a swimmable lake. */

#include <std.h>
#include <daemons.h>

inherit ROOM;

int do_swim(string str);

void create() {
    ::create();
    set_property("light", 2);
    set_property("indoors", 0);
    set_short("Shore of a Wide Lake");
    set_long(
        "The footpath ends at a muddy shore. A wide lake stretches away\n"
        "to the east, its far bank a low dark line. A narrow track\n"
        "leads northeast along the water's edge, the long way around.\n"
        "\n"
        "The water looks deep. You could try to swim across the lake."
    );
    set_exits( ([
        "west" : "/domains/newcamelot/areas/lakeway_path3",
        "northeast" : "/domains/newcamelot/areas/lakeway_north_bank"
    ]) );
    set_listen("default",
        "Water lapping at the shore.");
    set_smell("default",
        "Cold water and mud.");
    set_items( ([
        "lake" : "A wide grey lake. The far bank is a low dark line to the east.",
        "water" : "Cold and deep. Too deep to wade.",
        "shore" : "Mud and trampled reeds where the path ends.",
        "bank" : "The far bank is a long swim away, or a long walk around by the track.",
        "track" : "A narrow track through the reeds, running northeast along the shore."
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
                strsrch(lower_case(str), "across") == -1))
        return 0;

    player = this_player();

    if((int)player->query_property("swim_as_fish_active")) {
        tell_object(player,
            "You wade in and swim across the lake with ease.\n");
        tell_room(this_object(),
            (string)player->query_cap_name() +
            " wades into the lake and swims away across it.\n",
            ({ player }));
        player->move("/domains/newcamelot/areas/lakeway_far_shore");
        return 1;
    }

    swim_pct = (int)RIFTS_SKILLS_D->query_skill_percent(player, "swimming");

    if(swim_pct >= 40) {
        tell_object(player,
            "You wade in and swim across the lake.\n");
        tell_room(this_object(),
            (string)player->query_cap_name() +
            " wades into the lake and swims away across it.\n",
            ({ player }));
        player->move("/domains/newcamelot/areas/lakeway_far_shore");
        return 1;
    }

    if(swim_pct >= 1) {
        roll = random(100) + 1;
        if(roll <= swim_pct) {
            tell_object(player,
                "You struggle across the lake and drag yourself onto the far bank.\n");
            tell_room(this_object(),
                (string)player->query_cap_name() +
                " struggles out across the lake.\n",
                ({ player }));
            player->move("/domains/newcamelot/areas/lakeway_far_shore");
        } else {
            player->add_hp( -(random(6) + 1) );
            tell_object(player,
                "You flounder in the cold water and are forced back to the shore,\n"
                "coughing and soaked.\n");
            tell_room(this_object(),
                (string)player->query_cap_name() +
                " flounders in the water and splashes back to the shore.\n",
                ({ player }));
        }
        return 1;
    }

    tell_object(player,
        "You would need to know how to swim to cross this lake.\n");
    return 1;
}
