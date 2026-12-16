
varargs void say(mixed str, object ob) {
    if(!this_player()) error("say() makes no sense with no this_player()\n");
    if(!environment(this_player())) return;
    message("say", str+"", environment(this_player()),
      (objectp(ob) ? ({ this_player(), ob }) : ({ this_player() })));
}

/* tell_object() is for system/NPC text, not player tells. It uses the
   uncolored "info" class: the "tell" class is reserved for the tell and
   reply commands, which std/user.c colors blue (owner color policy), and
   "tell" is what tellblock blocks. */
void tell_object(object ob, mixed str) { message("info", str+"", ob); }

varargs void tell_room(object ob, mixed str, mixed exclude) {
    if(!ob) return;
    message("environment", (str ? str+"" : ""), ob,
      (exclude ? (pointerp(exclude) ? exclude : ({exclude})) : ({})));
}

varargs void shout(mixed str, mixed exclude) {
    if(objectp(exclude)) exclude = ({ exclude });
    else if(!pointerp(exclude)) exclude = ({});
    if(this_player()) exclude += ({ this_player() });
    message("shout", str+"", users(), exclude);
}

