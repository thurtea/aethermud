/* /domains/wizards/splynncryth/workroom.c
   Personal workroom for Splynncryth. */
#include <std.h>
#include <rooms.h>
inherit ROOM;
void create() {
    ::create();
    set_property("light", 3);
    set_property("indoors", 1);
    set_property("no attack", 1);
    set_short("Splynncryth's workroom");
    set_long(
        "A functional wizard workroom. Shelves line the walls.\n"
        "A large desk sits in the center. This is\n"
        "Splynncryth's private workspace.\n"
        "A reference manual sits on the desk.\n"
    );
    set_exits( (["out" : "/domains/wizards/hallway"]) );
}
void reset() {
    object bk;
    ::reset();
    if(!present("book", this_object())) {
        bk = clone_object("/domains/adm/wiz_tools/wiz_reference_book");
        if(bk) {
            bk->set_property("book_role", "admin");
            bk->move(this_object());
        }
    }
}
