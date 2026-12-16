// /cmds/mortal/_tongues.c
// tongues [<target>]  casts the Tongues spell (on yourself with no target)
//                     for a character who knows it
// tongues list        lists the languages spoken by each race; also the
//                     result for anyone who does not know the spell
// casting-20261127 (owner t16u: every spell name typed as one word works).
// Delegated default, owner may override.
#include <std.h>
#include <daemons.h>

inherit DAEMON;

string plural(string race)
{
  int rln;

  if(race[(rln = strlen(race)) - 1] == 'f')
    return (race[0..(rln - 2)] + "ves");
  return (race + "s");
}

int cmd_tongues(string str)
{
  string *races, *langs;
  int i, rln;

  if(!(str && lower_case(str) == "list") &&
     (int)"/daemon/magic_words_d"->try_named("tongues", str))
    return 1;

  races = (string *)LANG_D->all_races();
  langs = (string *)LANG_D->all_languages();
  
  for(i = 0, rln = sizeof(races); i < rln; i++)
    write(capitalize(langs[i]) + " is spoken by the " + 
	  capitalize(plural(races[i])) + ".");
  
  return 1;
}

int help()
{
  message("help", "Command: tongues [<target>]\n         tongues list\n\nIf you know the Tongues spell, "
	  "tongues casts it: on yourself with no target, or on a target (tongues thurtea).  "
	  "tongues list, or tongues for anyone without the spell, lists the languages spoken "
	  "by the different races.", this_player());
  message("help", "See also: languages, speak, shout, help spells", this_player());
  return 1;
}
