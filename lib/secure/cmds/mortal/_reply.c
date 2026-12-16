//     /bin/user/_reply.c
//     from the Nightmare mudlib
//     replies to the person who previously told to you
//     created by Descartes of Borg 06 february 1993
 
#include <std.h>
#include <daemons.h>
//#include <udp.h>
#include <tell.h>
 
inherit DAEMON;
 
/* Users get ({ prefix, body }) so std/user.c can color only the
   prefix; NPCs and other listeners keep the plain one-string form. */
static void tell_line(string cl, string pre, string body, object who) {
    if(userp(who)) message(cl, ({ pre, body }), who);
    else message(cl, pre + " " + body, who);
}

int cmd_reply(string str) {
    string reply, a, b;
    object ob;
 
    reply = (string)this_player()->query_property("reply");
    /* comms-20261122: a mortal may only answer a staff member who is
       online here (staff tells are the only way the addressee is set).
       Anything else is refused without naming the addressee. */
    if(!creatorp(this_player())) {
        ob = (reply && sscanf(reply, "%s@%s", a, b) != 2) ? find_living(reply) : 0;
        if(!ob || !userp(ob) || !creatorp(ob)) {
            message("my_action", "You have no staff conversation to reply to.",
              this_player());
            return 1;
        }
        if(!str) {
            message("my_action", "You would reply to " +
              ((int)ob->query_invis(this_player()) ? "someone" : (string)ob->query_cap_name()) +
              ".", this_player());
            return 1;
        }
    }
    if(!reply) reply = "no one";
    if(!str) {
       notify_fail("Current reply addressee: "+capitalize(reply)+"\n");
       return 0;
    }
    if(reply == "no one") {
       notify_fail("No current reply addressee.\n");
       return 0;
    }
    ob = find_living(reply);
    if(!ob && (sscanf(reply, "%s@%s", a, b) != 2)) {
       notify_fail(capitalize(reply)+" is not currently in our reality.\n");
       return 0;
    }
    if(sscanf(reply, "%s@%s", a, b) == 2) {
        a = lower_case(a);
        SERVICES_D->send_gtell(b, a, str);
       return 1;
    }
    if(ob->query_invis()) 
      reply = "someone";
 
    if(!interactive(ob) && userp(ob)) {
        notify_fail(ob->query_cap_name()+" is link-dead and cannot hear "
                    "you.\n");
        return 0;
    }
    tell_line("tell", (string)this_player()->query_cap_name()+" replies:",
      str, ob);
    tell_line("tell", sprintf("You reply to %s:",
      (string)ob->query_cap_name()), str, this_player());
    ob->set_property("reply", this_player()->query_name());
    return 1;
}
 
void help() {
    message("help",
      "Syntax: <reply [(message)]>\n\n"
      "With a message, it replies to the person who last told or replied "
      "to you.  Without a message, it shows who the current object of "
      "your reply would be.\n\nSee also: "
      "finger, gmuds, idle, muds, say, shout, tell, yell", this_player()
    );
}
