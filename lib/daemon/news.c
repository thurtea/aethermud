//	/adm/daemon/news_d.c
//	from the Nightmare mudlib
//	a news daemon for logging in
//	created by Descartes of Borg 13 february 1993
//      check added by Pallando, 29 january 1994

#include <std.h>
#include <news.h>

inherit DAEMON;

void read_news();
void class_news();
void high_mortal_news();
void immortal_news();
void arch_news();
void end_news();
private void paged();

/* chargenshow-20261130: players for whom a news page was shown in this login (it scrolls the creation step away). */
private mapping __Paged;

private int in_creation(object who) {
    string step;

    if(!who->query_race()) return 1;
    step = (string)who->getenv("creation_step");
    if(step && step != "" && step != "done") return 1;
    return 0;
}

void read_news() {
    if(file_size(NEWS) == (int)this_player()->query_news("general")) {
	class_news();
	return;
    }
    this_player()->set_news("general", file_size(NEWS));
    message("news", "\n%^RED%^General news:", this_player());
    message("news", (read_file(NEWS)||""), this_player());
    message("prompt", "Press <return> to continue: ", this_player());
    paged();
    input_to("class_news");
}

void class_news() {
    string cl;

    cl = (string)this_player()->query_class();
    if(!cl) cl = "child";
    /* New player news describes the game world. A character still in the
       creation void has not arrived anywhere yet, so it is held back (not
       marked read) and shown at the first login after creation. */
    if(cl == "child" && in_creation(this_player())) {
        high_mortal_news();
        return;
    }
    if(file_size(NEWS_DIR+cl) == (int)this_player()->query_news("class")) {
	high_mortal_news();
	return;
    }
    this_player()->set_news("class", file_size(NEWS_DIR+cl));
    if(cl == "child")
      message("news", "\n%^RED%^New player news:", this_player());
    else message("news", "\n%^RED%^"+capitalize(cl)+" news:", this_player());
    message("news", read_file(NEWS_DIR+cl), this_player());
    message("prompt", "Press <return> to continue: ", this_player());
    paged();
    input_to("high_mortal_news");
}

void high_mortal_news() {
    if(!high_mortalp(this_player()) ||
      file_size(HIGH_MORTAL_NEWS) == (int)this_player()->query_news("high mortal")) {
	immortal_news();
	return;
    }
    this_player()->set_news("high mortal", file_size(HIGH_MORTAL_NEWS));
    message("news", "\n%^RED%^High mortal news:", this_player());
    message("news", read_file(HIGH_MORTAL_NEWS), this_player());
    paged();
    input_to("immortal_news");
}

void immortal_news() {
    if(!creatorp(this_player()) ||
      file_size(IMMORTAL_NEWS) == (int)this_player()->query_news("immortal")) {
	    arch_news();
	    return;
    }
    this_player()->set_news("immortal", file_size(IMMORTAL_NEWS));
    message("news", "\n%^RED%^Immortal news:", this_player());
    message("news", read_file(IMMORTAL_NEWS), this_player());
    message("prompt", "\nPress <return> to continue: ", this_player());
    paged();
    input_to("arch_news");
}

void arch_news() {
    if(!archp(this_player()) || (file_size(ARCH_NEWS) == -1) ||
      file_size(ARCH_NEWS) == (int)this_player()->query_news("arch")) {
        end_news();
	return;
    }
    this_player()->set_news("arch", file_size(ARCH_NEWS));
    message("news", "\n%^RED%^Arch news:", this_player());
    message("news", read_file(ARCH_NEWS), this_player());
    message("prompt", "Press <return> to continue: ", this_player());
    paged();
    input_to("end_news");
}

private void paged() {
    if(!__Paged) __Paged = ([]);
    __Paged = filter(__Paged, (: objectp($1) :));
    __Paged[this_player()] = 1;
}

void end_news() {
    object who, env;
    string step;

    who = this_player();
    who->describe_current_room(1);
    /* chargenorder-20261207: a character still in creation gets its step here, once, after the news and the
       room, whether or not a news page was shown. The creation room no longer prints it on arrival (it did,
       and after a news page chargenshow-20261130 printed it again here, so the zone menu showed twice).
       A new character gets the zone menu; one resuming gets the creation room's welcome back and its step. */
    if(__Paged) map_delete(__Paged, who);
    env = environment(who);
    if(in_creation(who) && env && function_exists("creation_prompt", env)) {
        step = (string)who->getenv("creation_step");
        if(!step || step == "" || step == "region")
            env->creation_prompt("region");
        else if(function_exists("resume_creation", env))
            env->resume_creation();
        else
            env->creation_prompt(step);
    }
    message("loggedin", "", who);
}
