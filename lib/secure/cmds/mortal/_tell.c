#include <std.h>
#include <daemons.h>
#include <tell.h>

inherit DAEMON;

/* Users get ({ prefix, body }) so std/user.c can color only the
   prefix; NPCs and other listeners keep the plain one-string form. */
static void tell_line(string cl, string pre, string body, object who) {
    if(userp(who)) message(cl, ({ pre, body }), who);
    else message(cl, pre + " " + body, who);
}

/* stafftell-20261207 (owner decision 2026-12-07, partly reversing comms-20261122): a player may tell an
   online staff member, for example to request skills or an OCC. Player-to-player tells stay blocked. A name that
   is unknown, offline, a player, or staff the sender cannot see gets the same answer (NOT_REACHED), so tell never
   reveals who exists or is online. Players have no intermud tells. */
#define NOT_REACHED "Tell reaches online staff only. Type who to see who is on. To answer a staff member who " \
    "told you something, use reply <message>."

static int mortal_tell(string str) {
    string *words;
    string msg, nom, frm;
    object ob, tp;
    int i, maxi;

    tp = this_player();
    if(!str || !sizeof(str)) {
        message("my_action", "Syntax: tell <staff member> <message>", tp);
        return 1;
    }
    if(strsrch(str, "@") != -1) {
        message("my_action", NOT_REACHED, tp);
        return 1;
    }
    maxi = sizeof(words = explode(str, " "));
    ob = 0;
    msg = "";
    for(i = 0; i < maxi; i++) {
        nom = convert_name(implode(words[0..i], " "));
        ob = find_player(nom);
        if(ob && creatorp(ob) && interactive(ob)) {
            if(i + 1 < maxi) msg = implode(words[i+1..maxi-1], " ");
            break;
        }
        ob = 0;
    }
    if(!ob) {
        message("my_action", NOT_REACHED, tp);
        return 1;
    }
    if(msg == "") {
        message("my_action", "What do you wish to tell?", tp);
        return 1;
    }
    if((int)ob->query_invis(tp) || hiddenp(ob)) {
        /* As for staff tells to an unseen target: delivered, and the sender sees the not-reached answer. */
        if(!(int)ob->query_blocked("tell")) {
            tell_line("tell", (string)tp->query_cap_name() + " tells you:", msg, ob);
            ob->set_property("reply", (string)tp->query_name());
        }
        message("my_action", NOT_REACHED, tp);
        return 1;
    }
    if((int)ob->query_blocked("tell")) {
        message("my_action", (string)ob->query_cap_name() + " is blocking all tells.", tp);
        return 1;
    }
    if(archp(ob)) frm = (string)tp->query_CapName();
    else frm = (string)tp->query_cap_name();
    tell_line("tell", frm + " tells you:", msg, ob);
    ob->set_property("reply", (string)tp->query_name());
    if(query_idle(ob) > 60)
        message("my_action", (string)ob->query_cap_name() +
          " is idle and may not have been paying attention.", tp);
    else if(in_edit(ob) || in_input(ob))
        message("my_action", (string)ob->query_CapName() + " is in input "
          "and may not be able to respond.", tp);
    tell_line("my_action", "You tell " + (string)ob->query_CapName() + ":", msg, tp);
    return 1;
}

int cmd_tell(string str) {
    string *words;
    mixed mud;
    object ob;
    int i, maxi;
    string who, msg, tmp;

    /* Players: online staff only (mortal_tell above). */
    if(!creatorp(this_player())) return mortal_tell(str);
    if(!str) return notify_fail("Syntax: <tell [who] [message]>\n");
    mud = 0;
    if((maxi=sizeof(words = explode(str, "@"))) > 1) {
        who = convert_name(words[0]);
        if(maxi > 2) words[1] = implode(words[1..maxi-1], "@");
        maxi = sizeof(words = explode(words[1], " "));
        for(i=0; i<maxi; i++) {
            tmp = lower_case(implode(words[0..i], "."));
            if((int)NETWORK_D->mud_exists(tmp)) {
                mud = tmp;
                if(i+1 < maxi) msg = implode(words[i+1..maxi-1], " ");
                else msg = "";
                break;
            }
        }
        if(msg == "") return notify_fail("Syntax: <tell [who] [message]>\n");
        if(!mud) mud = -1;
    }
    if(!mud || mud == -1) {
        maxi = sizeof(words = explode(str, " "));
        who = 0;
        for(i=0; i<maxi; i++) {
            if(ob=find_living(tmp=convert_name(implode(words[0..i], " ")))) {
                who = tmp;
                if(i+1 < maxi) msg = implode(words[i+1..maxi-1], " ");
                else msg = "";
                break;
            }
        }
        if(!who) {
            if(!mud) return notify_fail("Tell whom what?\n");
            else return notify_fail(mud_name()+" is not aware of that mud.\n");
        }
        if(msg == "") return notify_fail("What do you wish to tell?\n");
    }
    else SERVICES_D->send_gtell(mud, who, msg);
    if(ob) {
        string frm;

        if(archp(ob)) frm = (string)this_player()->query_CapName();
        else frm = (string)this_player()->query_cap_name();
        tell_line("tell", frm + " tells you:", msg, ob);
        if((int)ob->query_invis(this_player()) || hiddenp(ob)) {
            ob->set_rproperty("reply", (string)this_player()->query_name());
            message("error", "Tell whom what?", this_player());
            return 1;
        }
        else if(userp(ob) && !interactive(ob))
          message("my_action", (string)ob->query_CapName()+
            " is net-dead.", this_player());
        else if(userp(ob) && (query_idle(ob) > 60))
          message("my_action", (string)ob->query_cap_name()+
            " is idle and may not have been paying attention.", this_player());
        else if((int)ob->query_blocked("tell")) { 
            message("my_action", (string)ob->query_cap_name()+" is blocking "+
            "all tells.", this_player());
            return 1;
        }
        else if(in_edit(ob) || in_input(ob))
          message("my_action", (string)ob->query_CapName()+" is in input "+
            "and may not be able to respond.", this_player());
        tell_line("my_action", "You tell "+(string)ob->query_CapName()+":",
          msg, this_player());
        ob->set_property("reply", (string)this_player()->query_name());
    }
    return 1;
}

void help() {
    message("help",
      "Syntax: <tell [player] [message]>\n"
      "        <tell [player]@[mud] [message]>\n\n"
      "Players may tell an online staff member, for example to request skills\n"
      "or an OCC; tells between players are not available (use telepathy).\n"
      "Staff may tell anyone on this mud or on another mud when a mud name "
      "is specified.  For muds with more than one word in their names, use "
      ". (periods) instead of spaces.  Example: tell "
      "descartes@realms.of.chaos hi\n\n"
      "See also: telepathy, introduce, say, shout, yell, emote", this_player()
    );
}

string morse(string msg) {
mapping __Morse;
    string tmp;
    int x, i;
__Morse = ([ "a" : ".-", "b" : "-...", "c" : "-.-.",
"d" : "-..", "e" : ".", "f" : "..-.", "g" : "--.", "h" : "....", "i" : "..",
"j" : ".---", "k" : "-.-", "l" : ".-..", "m" : "--", "n" : "-.", "o" : "---", 
"p" : ".--.", "q" : "--.-", "r" : " .-.", "s" : "...", "t" : "-", "u" : "..-", 
"v" : "...-", "w" : ".--", "x" : "-..-", "y" : "-.--", "z" : "--..",
"1" : ".----", "2" : "..---", "3" : "...--", "4" : "....-", "5" : ".....",
"6" : " -....", "7" : "--...", "8" : "---..", "9" : "----.","0" : " -----" ]);
    for(tmp = "", x = strlen(msg), i=0; i< x; i++) {
        if(__Morse[msg[i..i]]) tmp += __Morse[msg[i..i]]+" ";
        else tmp += msg[i..i]+ " ";
    }
    return tmp;
}
