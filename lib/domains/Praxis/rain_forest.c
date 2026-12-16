inherit "std/room";

#define MON_PATH "/domains/Praxis/monsters/"

void create() {
  ::create();
    set_property("light", 1);
    set_property("outdoors", 1);
    set_short( "Deep in the rain forest");
    set_long(
	"You are deep inside a tropical rain forest.");
    set_items(
	([ "forest" : "A very humid jungle away from civilization."]) );
    /* fixes-20261201 (owner decision W1, 2026-12-01): exit(s) to /domains/Jungle/jungle1 removed; the destination does not exist in this lib. */
    set_exits(
	      (["southwest" : "/domains/Praxis/jungle"]) );
}

void reset() {
    int i;
    ::reset();
    if(!present("jungle stalker", this_object())) {
        i = 1 + random(2);
        while(i-- > 0)
            clone_object(MON_PATH+"jungle_stalker.c")->move(this_object());
    }
}
