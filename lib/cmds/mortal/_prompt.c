/* /cmds/mortal/_prompt.c
   prompt-20261122: a front end for the PROMPT setting (the same value
   'setenv PROMPT' stores). It never changes a prompt unless the player
   asks.
     prompt          show the current prompt and the choices
     prompt rifts    [MDC 120/120 PPE 10/20 ISP 30/40] >
   vitals-20261127: the status prompt is also the default for a character
   with no PROMPT setting (std/user/nmsh.c query_prompt).
     prompt plain    the plain "> " prompt
     prompt <text>   a custom prompt, tokens as in 'help prompt' */

#include <std.h>
#include <config.h>

inherit DAEMON;

#define RIFTS_PROMPT "${status} >"

private void set_prompt(string val) {
    if(val == DEFAULT_PROMPT) this_player()->setenv("PROMPT", val);
    else this_player()->setenv("PROMPT", val + " ");
    this_player()->reset_prompt();
}

int cmd_prompt(string str) {
    string cur;

    if(!str || str == "") {
        cur = (string)this_player()->getenv("PROMPT");
        if(!stringp(cur) || cur == "") cur = RIFTS_PROMPT + " (the default)";
        message("info", "Your prompt setting is: " + cur + "\n"
          "  prompt rifts   show your body, PPE and ISP (MDC, or HP and SDC)\n"
          "  prompt plain   the plain prompt\n"
          "  prompt <text>  a custom prompt; see 'help prompt' for tokens", this_player());
        return 1;
    }
    switch(lower_case(str)) {
    case "rifts":
        set_prompt(RIFTS_PROMPT);
        message("info", "Prompt set to the Rifts status prompt. Type 'prompt plain' "
          "to return to the plain prompt.", this_player());
        return 1;
    case "plain": case "default": case "off":
        set_prompt(DEFAULT_PROMPT);
        message("info", "Prompt set to the plain prompt.", this_player());
        return 1;
    }
    set_prompt(str);
    message("info", "Prompt set to: " + str, this_player());
    return 1;
}

void help() {
    message("help", read_file("/doc/help/user/prompt"), this_player());
}
