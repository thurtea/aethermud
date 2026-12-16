#include <std.h>
#include <objects.h>
#include <security.h>
#include <commands.h>
#include "users.h"

inherit DAEMON;
inherit OB_USER;

void create() {
    daemon::create();
    user::create();
}

void change_password(string who, string passwd) {
    if(!((int)master()->valid_apply( ({ "law" }) ))) return;
    if(!stringp(who) || !stringp(passwd)) return;
    if(member_group(who, "assist") || member_group(who, "superuser")) return;
    if(!user_exists(who)) return;
    if(find_player(who)) return;
    unguarded((: restore_object, DIR_USERS+"/"+who[0..0]+"/"+who :));
    this_object()->set_password(crypt(passwd, 0));
    unguarded((: save_object, DIR_USERS+"/"+who[0..0]+"/"+who :));
}

/* Offline rank/level change. Returns 1 only if the change was applied and
   saved; the rank check itself happens in set_position(). */
int xmote(string who, string pos, int lev) {
    if(!((int)master()->valid_apply( ({ "assist" }) ))) return 0;
    if(!stringp(who) || !user_exists(who)) return 0;
    if(member_group(who, "superuser")) return 0;
    if(find_player(who)) return 0;
    unguarded((: restore_object, DIR_USERS+"/"+who[0..0]+"/"+who :));
    /* Level-only change: same target rule as set_position(); only a head
       arch may change the level of an arch or head arch. */
    if(lev && !pos && (!this_player() || !archp(this_player()) ||
       ((lower_case((string)query_position()) == "arch" ||
         lower_case((string)query_position()) == "head arch") &&
        lower_case((string)this_player()->query_position()) != "head arch"))) {
        catch(log_file("adm/position_changes", sprintf("%s offline target=%s "
            "level %d REFUSED (rank)\n", ctime(time()), who, lev)));
        return 0;
    }
    if(pos && !((int)this_object()->set_position(pos))) {
        catch(log_file("adm/position_changes", sprintf("%s offline target=%s "
            "-> %s REFUSED\n", ctime(time()), who, pos)));
        return 0;
    }
    if(pos)
        catch(log_file("adm/position_changes", sprintf("%s offline target=%s "
            "-> %s saved\n", ctime(time()), who, pos)));
    if(lev) this_object()->set_level(lev);
    unguarded((: save_object, DIR_USERS+"/"+who[0..0]+"/"+who :));
    return 1;
}

void suicide(string who) {
    if(!((int)master()->valid_apply(({ who })))) return;
    if(!((int)master()->valid_apply(({ (string)this_player(1)->query_name()}))))
      return;
    if(archp(this_player())) return;
    this_player()->remove();
    log_file("suicide", who+" at "+ctime(time())+"\n");
    delete_user(who);
}

static private void delete_user(string who) {
    string tmp;

    rename(sprintf("%s/%s/%s%s", DIR_USERS, who[0..0], who, __SAVE_EXTENSION__),
      sprintf("%s/rid/%s%s", DIR_USERS, who, __SAVE_EXTENSION__));
    if(unguarded((: file_exists, tmp = DIR_ACCOUNTS+"/"+who+__SAVE_EXTENSION__ :)))
      unguarded((: rm, tmp :));
}

void setup() { }

int remove() { return daemon::remove(); }

