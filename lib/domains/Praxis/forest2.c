#include <std.h>

inherit ROOM;

#define MON_PATH "/domains/Praxis/monsters/"

void create() {
    ::create();
    set_property("light", 1);
    set_property("no castle", 1);
    set_short("a path in the North Forest");
    set_long(
      "The small footpath is leading you further and further into the "
"depths of North Forest. The forest becomes much denser, and the "
"the trees indicate that this is the older section of the "
"forest. The foliage is so dense, that little light can filter "
"through. North leads further into the forest, and south takes you "
"back towards the main village. East you can see another path heading off.");
    /* fixes-20261201 (owner decision W1, 2026-12-01): exit(s) to /domains/Library/forest removed; the destination does not exist in this lib. */
    set_exits(
	      (["north" : "/domains/Praxis/forest3",
		"south" : "/domains/Praxis/forest1"]) );
    set_items(
        (["footpath" : "A small path through the huge North Forest.",
	"forest" : "The North Forest. It is not a very well-traveled "
	  "place.",
({ "trees", "tree" }) : "The trees are huge and forebodding.",
"foliage" : "The foliage is a very dark colored green."
]) );
}

void reset() {
    int i;
    ::reset();
    if(!present("plains wolf", this_object())) {
        i = 1 + random(2);
        while(i-- > 0)
            clone_object(MON_PATH+"plains_wolf.c")->move(this_object());
    }
}

