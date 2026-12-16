/* /cmds/mortal/_metamorph.c
   Metamorph command for shapeshifting RCC players.

   Races with access:
     dragons (great horned, fire, ice, thunder lizard, hatchling)
                          - humanoid forms; costs PPE and lasts a limited
                            time that grows with level (see below)
     changeling           - humanoid forms, innate, no cost or time limit
     secondary vampire    - human form only
     wild vampire         - human form only

   Dragon rules (2026-11-13):
     Cost:     METAMORPH_PPE PPE each time you take a form (reverting is free).
     Duration: METAMORPH_SECS_PER_LEVEL x level (1 hour per level); you
               revert automatically when it runs out (checked by
               /std/user.c heart_beat via expire_metamorph()).
     While in a smaller form: no breath weapon and no natural flight.

   Syntax:
     metamorph             - show current form (and time left)
     metamorph human       - take human form
     metamorph <form>      - take another humanoid form (see FORMS)
     metamorph dragon      - revert to true dragon form
     metamorph true        - revert to true form (all races) */

#include <std.h>
#include <daemons.h>

inherit DAEMON;

#define METAMORPH_PPE            20
#define METAMORPH_SECS_PER_LEVEL 3600

/* Humanoid forms a shapeshifter may assume. */
#define FORMS ({ "human", "elf", "dwarf", "atlantean", "ogre", "orc", \
                 "goblin", "troll" })

private int is_dragon_race(object pl) {
    return (strsrch(lower_case((string)pl->query_race()), "dragon") != -1);
}

private int can_metamorph(object pl) {
    string race;
    race = lower_case((string)pl->query_race());
    if((int)RIFTS_D->is_admin_race(race)) return 1;
    return (strsrch(race, "dragon") != -1 ||
            strsrch(race, "changeling") != -1 ||
            strsrch(race, "vampire") != -1);
}

private int vampire_only(object pl) {
    string race;
    race = lower_case((string)pl->query_race());
    return (strsrch(race, "vampire") != -1 &&
            strsrch(race, "dragon") == -1 &&
            strsrch(race, "changeling") == -1);
}

private string article(string s) {
    if(!s || !strlen(s)) return "a";
    switch(s[0]) {
    case 'a': case 'e': case 'i': case 'o': case 'u': return "an";
    }
    return "a";
}

private string time_left(object pl) {
    int left, h, m;

    left = (int)pl->query_property("metamorph_until") - time();
    if(left <= 0) return "";
    h = left / 3600;
    m = (left % 3600) / 60;
    if(h) return h + "h " + m + "m";
    return m + "m";
}

/* Revert pl to true form.  expired = 1 when the duration ran out. */
private void do_revert(object pl, int expired) {
    object *worn;
    object *to_remove;
    string true_race;
    int i;

    true_race = (string)pl->query_race();
    pl->set_property("metamorphed",     0);
    pl->set_property("metamorph_until", 0);
    pl->set_property("current_form",    true_race);
    pl->set_property("apparent_race",   true_race);

    if(is_dragon_race(pl)) {
        pl->set_property("dragon_sized", 1);
        /* strip non-dragon-sized armor */
        worn = (object *)pl->query_worn();
        to_remove = ({});
        if(worn && sizeof(worn)) {
            for(i = 0; i < sizeof(worn); i++) {
                if(worn[i] && !(int)worn[i]->query_property("dragon_sized"))
                    to_remove += ({ worn[i] });
            }
            for(i = 0; i < sizeof(to_remove); i++) {
                tell_object(pl, "Your returning dragon form tears free from " +
                    (string)to_remove[i]->query_short() + ".\n");
                to_remove[i]->unwear();
            }
        }
    }

    if(expired)
        tell_object(pl, "Your hold on your borrowed shape gives out. "
            "Your true nature reasserts itself.\n");
    else
        tell_object(pl, "You release your held form. "
            "Your true nature reasserts itself.\n");
    if(environment(pl))
        pl->tell_room_living(environment(pl), pl, 0,
            " shimmers and returns to their true form.\n");
}

/* Called from /std/user.c heart_beat when metamorph_until has passed. */
void expire_metamorph(object pl) {
    if(!pl) return;
    if(!(int)pl->query_property("metamorphed")) {
        pl->set_property("metamorph_until", 0);
        return;
    }
    do_revert(pl, 1);
}

int cmd_metamorph(string str) {
    object pl;
    string target_form;
    string current;
    int ppe, level, dur;

    pl = this_player();
    if(!can_metamorph(pl)) {
        write("You do not have the ability to change form.\n");
        return 1;
    }

    if(!str || str == "") {
        current = (string)pl->query_property("current_form");
        if(!current || current == "")
            current = (string)pl->query_race();
        write("Current form: " + capitalize(current) + "\n");
        if((int)pl->query_property("metamorphed") &&
           (int)pl->query_property("metamorph_until") > 0)
            write("Time remaining: " + time_left(pl) + "\n");
        return 1;
    }

    target_form = lower_case(str);

    if(target_form == "true" ||
       target_form == "dragon" ||
       target_form == "true form" ||
       target_form == "natural") {
        if(!(int)pl->query_property("metamorphed")) {
            write("You are already in your natural form.\n");
            return 1;
        }
        do_revert(pl, 0);
        return 1;
    }

    if(target_form == "humanoid") target_form = "human";

    if(vampire_only(pl) && target_form != "human") {
        write("Vampires can only take human form.\n");
        return 1;
    }
    if(member_array(target_form, FORMS) == -1) {
        write("You cannot take that shape. Valid forms: " +
            implode(FORMS, ", ") + ".\n");
        return 1;
    }
    if((int)pl->query_property("metamorphed") &&
       (string)pl->query_property("current_form") == target_form) {
        write("You already wear the shape of " + article(target_form) + " " +
            target_form + ".\n");
        return 1;
    }

    if(is_dragon_race(pl)) {
        ppe = (int)pl->query_stats("PPE");
        if(ppe < METAMORPH_PPE) {
            write("You need " + METAMORPH_PPE + " PPE to hold a smaller form "
                "(you have " + ppe + ").\n");
            return 1;
        }
        pl->set_stats("PPE", ppe - METAMORPH_PPE);
        level = (int)pl->query_level();
        if(level < 1) level = 1;
        dur = level * METAMORPH_SECS_PER_LEVEL;
        pl->set_property("metamorph_until", time() + dur);
        pl->set_property("dragon_sized", 0);
        if((int)pl->query_property("racial_flying")) {
            pl->remove_property("racial_flying");
            write("You fold your wings and drop to the ground.\n");
        }
    }

    /* apply transformation */
    pl->set_property("metamorphed",   1);
    pl->set_property("current_form",  target_form);
    pl->set_property("apparent_race", target_form);

    if(is_dragon_race(pl)) {
        write("Your massive form flows inward. You take on the appearance of " +
            article(target_form) + " " + target_form + ".\n"
            "In this form you can wear " + target_form + "-sized armor, but you "
            "cannot fly or use your breath weapon.\n"
            "The shape will hold for about " + time_left(pl) + " (" +
            METAMORPH_PPE + " PPE spent).\n");
    } else {
        write("Your body reshapes. You now appear to be " +
            article(target_form) + " " + target_form + ".\n");
    }
    /* Onlookers see only a generic shimmer, named by the NEW appearance,
       so the disguise is not given away to strangers. */
    pl->tell_room_living(environment(pl), pl, 0,
        " shimmers briefly as the air ripples around them.\n");
    return 1;
}

void help() {
    write(
        "Syntax: metamorph\n"
        "        metamorph human\n"
        "        metamorph <form>\n"
        "        metamorph dragon | true\n\n"
        "Shapeshifting ability for dragon, changeling, and vampire races.\n"
        "Forms: human, elf, dwarf, atlantean, ogre, orc, goblin, troll\n"
        "(vampires: human only).\n\n"
        "Dragons spend " + METAMORPH_PPE + " PPE to take a form, which lasts one hour\n"
        "per level before you revert automatically. While in a smaller form\n"
        "you cannot fly or use your breath weapon, and strangers see only\n"
        "your assumed shape. Reverting to dragon form removes any armor that\n"
        "is not dragon-sized.\n"
    );
}
