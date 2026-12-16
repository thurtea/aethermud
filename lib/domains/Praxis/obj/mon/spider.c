// /domains/Praxis/obj/mon/spider.c
// Semi-Random spiders for the Pit of Spiders
// Part of the Mortal Law system at Nightmare
// Created by Manny@Nightmare 940831

#include <std.h>

inherit MONSTER;

int death_func(object killer);   /* hooks-20261209: create() names it before its definition */

create() {
  ::create();
  set_name("spider");
  switch(random(5)) {
    case 0:
      set_id( ({ "spider", "leaper", "black leaper" }) );
      set_short("Black Leaper");
      set_long("There are few spiders larger and more greusome than "
          "the infamous Black Leaper..");
      set_level(20);
      set_spell_chance(50);
      break;
    case 1:
    case 2:
      set_id( ({ "spider", "timber spider", "giant timber spider" }) );
      set_short("Giant Timber Spider");
      set_long("A very large and ugly grey spider. It looks quite "
          "hungry.");
      set_level(random(3)+12);
      set_spell_chance(20);
      break;
    default:
      set_id( ({ "spider", "cave spider" }) );
      set_short("Praxis cave spider");
      set_long("A medium-sized black spider with a cresent-shaped "
          "moon on its tail end.");
      set_level(random(3)+8);
      break;
  }
  set_race("insect");
  set_gender("male");
  set_body_type("insectoid");
  set_spells( ({"poison"}) );
  set_aggressive(999999);
  /* hooks-20261209: (:"death_func":) only returned the string "death_func", so the hook never ran. (: death_func :)
     calls it; it returns 1 so std/monster.c die() goes on: corpse, removal, base kill award (exp / 50). */
  set_die( (: death_func :) );
}

int death_func(object killer) {
  message("say", "%^RED%^"+this_object()->query_name()+" squeals out "
      "a loud shreak, then falls dead.", environment(this_object()));
  if(!present("spider", environment(this_object()))) {
    int x;

    message("say", "%^RED%^You notice additional spiders "
        "creeping in from cracks at the base of the pit!",
        environment(this_object()));
    for(x=0; x<10; ++x) {
      /* hooks-20261209: was "/"+__DIR__+"obj/mon/spider", which from this folder names obj/mon/obj/mon/spider */
      new(base_name(this_object()))->move(environment(this_object()));
    }
  }
  return 1;
}
