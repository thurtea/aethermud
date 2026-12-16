// /secure/daemon/wiztools.c
// AetherMUD  -  Wizard tool distribution daemon
// Called from user.c set_position() when a player is promoted to a wiz rank,
// and from user.c ensure_wiz_tools() at login.
// Tools only carry the verbs; every tool re-checks the holder's CURRENT rank
// when used, so possessing a tool never grants authority.

#include <std.h>
#include <security.h>
#include <move.h>
#include <rooms.h>

#define WIZ_TOOL_PATH "/domains/adm/wiz_tools/"

/* Tools each position is entitled to, in grant order. */
string *tools_for_position(string position) {
    if(!position) return ({});
    switch(lower_case(position)) {
    case "head arch":
    case "arch":
        return ({ "staff_of_demotion", "staff_of_dominion",
                  "staff_of_creation", "rp_skill_tool", "tattoo_gun" });
    case "creator":
    case "immortal":
        return ({ "staff_of_creation" });
    case "rp_wiz":
        return ({ "rp_skill_tool", "tattoo_gun", "skill_slip" });
    case "domain_wiz":
        return ({ "staff_of_dominion" });
    case "apprentice":
        return ({ "apprentice_kit" });
    }
    return ({});
}

private string grant_message(string position, string tool) {
    switch(lower_case(position)) {
    case "head arch":
    case "arch":
        if(tool == "staff_of_demotion")
            return "The powers of administration place a staff of demotion in your hands.";
        break;
    case "creator":
    case "immortal":
        if(tool == "staff_of_creation")
            return "The powers of creation place a staff of creation in your hands.";
        break;
    case "rp_wiz":
        if(tool == "rp_skill_tool")
            return "The powers of roleplay place an RP-Wiz Skill Tool in your hands.";
        if(tool == "tattoo_gun")
            return "A tattoo-gun materializes in your hands.";
        break;
    case "domain_wiz":
        if(tool == "staff_of_dominion")
            return "The powers of dominion place a staff of dominion in your hands.";
        break;
    case "apprentice":
        if(tool == "apprentice_kit")
            return "An apprentice kit appears in your hands. Type 'kit' to begin\n"
                   "your track task (rp, domain, or coding).";
        break;
    }
    return 0;
}

void remove_tools(object player) {
    object *inv;
    string bn;
    int i;

    if(!player || !objectp(player)) return;
    inv = all_inventory(player);
    for(i = 0; i < sizeof(inv); i++) {
        bn = base_name(inv[i]);
        if(bn && strsrch(bn, "wiz_tools") != -1) {
            inv[i]->remove();
            if(objectp(inv[i])) destruct(inv[i]);
        }
    }
}

private object grant_tool(object player, string position, string tool) {
    object ob;
    string msg;

    ob = clone_object(WIZ_TOOL_PATH + tool);
    if(!ob) return 0;
    if((int)ob->move(player) != MOVE_OK) {
        /* Too heavy to carry, or refused: do not leave it in limbo and do
           not claim it was given. */
        catch(log_file("adm/wiztools", sprintf("%s could not give %s to %s "
            "(move refused)\n", ctime(time()), tool,
            (string)player->query_name())));
        tell_object(player, "You could not take the " +
            replace_string(tool, "_", " ") + " (too heavy to carry?).");
        destruct(ob);
        return 0;
    }
    msg = grant_message(position, tool);
    if(msg) tell_object(player, msg);
    return ob;
}

void give_tools(object player, string position) {
    string *tools;
    int i;

    if(!player || !objectp(player)) return;
    if(!interactive(player))        return;

    remove_tools(player);
    tools = tools_for_position(position);
    for(i = 0; i < sizeof(tools); i++)
        grant_tool(player, position, tools[i]);
}

/* A character still in creation (no race yet, or creation_step not done)
   has no carrying capacity, so tools are not offered until creation ends. */
private int in_creation(object player) {
    string step;

    if(!player->query_race()) return 1;
    step = (string)player->getenv("creation_step");
    if(step && step != "" && step != "done") return 1;
    return 0;
}

private int restore_missing(object player, string position);

/* Restore only the tools missing for the player's current position.
   Looks through carried containers too, so a tool kept in a bag is not
   duplicated. Only the player object itself may ask for its own tools. */
int ensure_tools(object player, string position) {
    if(!player || !objectp(player)) return 0;
    if(previous_object() != player) return 0;
    if(!interactive(player)) return 0;
    if(position != (string)player->query_position()) return 0;
    if(in_creation(player)) return 0;
    return restore_missing(player, position);
}

/* Called by the character creation room when a staff character finishes
   creation, so the tools arrive then instead of at the next login. Grants
   only what the CURRENT position is entitled to and is missing. */
int ensure_tools_after_creation(object player) {
    if(!player || !objectp(player)) return 0;
    if(!previous_object() || base_name(previous_object()) != ROOM_SETTER)
        return 0;
    if(player != this_player() || !interactive(player)) return 0;
    if(!creatorp(player) || in_creation(player)) return 0;
    return restore_missing(player, (string)player->query_position());
}

private int restore_missing(object player, string position) {
    string *tools;
    string *have;
    object *inv;
    int i, n;

    tools = tools_for_position(position);
    if(!sizeof(tools)) return 0;
    inv = deep_inventory(player);
    have = ({});
    for(i = 0; i < sizeof(inv); i++)
        if(inv[i]) have += ({ base_name(inv[i]) });
    n = 0;
    for(i = 0; i < sizeof(tools); i++) {
        if(member_array(WIZ_TOOL_PATH + tools[i], have) != -1) continue;
        if(grant_tool(player, position, tools[i])) n++;
    }
    if(n)
        catch(log_file("adm/wiztools", sprintf("%s restored %d missing tool%s "
            "for %s (%s)\n", ctime(time()), n, n == 1 ? "" : "s",
            (string)player->query_name(), position)));
    return n;
}
