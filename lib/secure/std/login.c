/*    /adm/obj/login.c
 *    from Nightmare IV
 *    the login object, connecting players to their objects
 *    created by Descartes of Borg 940115
 */

#include <config.h> 
#include <news.h>
#include <flags.h>
#include <security.h> 
#include <daemons.h> 
#include <objects.h>
 
#define ACCOUNT_D "/secure/daemon/account_d"

static private int __CrackCount, __CopyExists; 
static private string __Name, __CapName, __Client; 
static private object __Player; 
/* Accounts (2026-11-21): set once the account password has been accepted. */
static private string __Account;
static private string __NewName, __NewCap;
static private int __LinkFails;
/* acctmenu-20261122: the account menu as last displayed, one ({ kind, arg })
   per numbered line. show_menu() builds it; menu_choice() dispatches only
   from it, so the numbers shown and the numbers accepted cannot differ. */
static private mixed *__Menu;
 
static void logon();
static void get_name(string str);
string query_name();
static void get_password(string str);
static private int locked_access();
static private int check_password(string str);
static private int valid_site(string ip);
static private int boot_copy();
static void disconnect_copy(string str);
static private void exec_user();
static void new_user(string str);
static void choose_password(string str);
static void confirm_password(string str2, string str1);
static int register_client();
static void continue_login();
static void choose_gender(string str);
static void enter_email(string str);
static void enter_real_name(string str);
static void idle();
static void receive_message(string cl, string msg);
static private void internal_remove();
void remove();
static void account_password(string str);
static void new_account(string str);
static void choose_account_password(string str);
static void confirm_account_password(string str2, string str1);
static void show_menu();
static void menu_choice(string str);
static private mixed *build_menu();
static private string menu_label(mixed *act);
static private int account_full();
static private void select_character(string ch);
static private void prompt_new_name();
static void new_char_name(string str);
static void new_char_confirm(string str);
static void new_account_email(string str);
static void new_char_cap(string str);
static private void cancel_creation();
static private void finish_new_character();
static private void touch();
static private string strip_ws(string s);
static void link_name(string str);
static void link_password(string str, string nom);
static void staff_password(string str);
static private int privileged(object ob, string nom);
static private void enter_character();

void create() { 
    __Name = ""; 
    __Account = 0;
    __Client = 0;
    __CrackCount = 0; 
    __Player = 0; 
  } 
 
static void logon() { 
    call_out("idle", LOGON_TIMEOUT); 
    receive(read_file(WELCOME));
    receive("\nWhat name do you wish? ");
    input_to("get_name"); 
} 
 
static void get_name(string str) { 
    if(!str || str == "") { 
        receive("\nInvalid entry.  Please try again.\n");
        internal_remove();
        return; 
      } 
    if(sscanf(str, "%s:%s", __CapName, __Client) != 2) {
        __Client = 0;
        __Name = convert_name(__CapName = str);
    }
    else {
        __Name = convert_name(__CapName);
        receive("\n");
        if(find_player(__Name)) __CopyExists = 1;
        else __CopyExists = 0;
        if(!register_client()) return;
    }
    if(find_player(__Name)) __CopyExists = 1;
    else __CopyExists = 0;
    continue_login();
}

static void continue_login() {
    string pd_name;
    string pd_killer;
    string pd_stone;
    int pd_level;

    if((int)master()->is_locked()) {
        message("news", read_file(LOCKED_NEWS), this_object());
        if(locked_access()) 
          message("system", "\n    >>> Access allowed <<<\n", this_object()); 
        else { 
            message("system", "\n    >>> Access denied <<<\n", this_object()); 
            internal_remove();
            return; 
          } 
      } 
    /* Accounts: an account name opens the account; a character that belongs
       to an account is reached through that account's menu only. Characters
       on no account (all characters made before accounts) log in as before. */
    if((int)ACCOUNT_D->account_exists(__Name)) {
        message("password", "Account password: ", this_object());
        if(__Client) input_to("account_password");
        else input_to("account_password", I_NOECHO | I_NOESC);
        return;
    }
    if(ACCOUNT_D->owner_of(__Name)) {
        message("system", sprintf("\n%s is a character on an account. Log in "
          "with the account name to play %s.\n", capitalize(__Name),
          capitalize(__Name)), this_object());
        message("prompt", "\nWhat name do you wish? ", this_object());
        input_to("get_name");
        return;
    }
    if(!user_exists(__Name)) { 
        if(!((int)BANISH_D->valid_name(__Name))) { 
            message("system", sprintf("\n%s is not a valid name choice for %s.\n", 
              capitalize(__Name), mud_name()), this_object()); 
            message("system", sprintf("Names must be alphabetic characters no " 
              "longer than %d letters,\nand no less than %d letters.\n", 
              MAX_USER_NAME_LENGTH, MIN_USER_NAME_LENGTH), this_object()); 
            message("prompt", "\nPlease enter another name: ", this_object()); 
            input_to("get_name"); 
            return; 
          } 
        if(!((int)BANISH_D->allow_logon(__Name, query_ip_number()))) { 
            message("news", read_file(REGISTRATION_NEWS), this_object()); 
            internal_remove();
            return; 
          } 
        /* A new name creates an ACCOUNT, never a character by itself. */
        message("system", sprintf("\nThere is no account or character named %s.\n",
          capitalize(__Name)), this_object());
        message("prompt", sprintf("Create a new account named %s? (y/n) ",
          capitalize(__Name)), this_object());
        input_to("new_account");
        return; 
      } 
    if(!((int)BANISH_D->allow_logon(__Name, query_ip_number()))) { 
        message("news", read_file(BANISHED_NEWS), this_object()); 
        internal_remove();
        return; 
      } 
    __Player = (object)master()->player_object(__Name);
   if(!__Player){
    //debug_message("no player, dude.");
   }
    if(__Player && (int)__Player->query_property("permanently_dead")) {
        pd_name   = (string)__Player->query_cap_name();
        pd_level  = (int)__Player->query_property("death_level");
        pd_killer = (string)__Player->query_property("death_killer");
        if(!pd_name || pd_name == "")   pd_name   = capitalize(__Name);
        if(!pd_killer || pd_killer == "") pd_killer = "the Rifts";
        pd_stone = sprintf(
            "\n+-----------------------------+\n"
            "|                             |\n"
            "|         R . I . P .         |\n"
            "|                             |\n"
            "|  %-25s  |\n"
            "|  Level %-21d|\n"
            "|  Slain by: %-17s|\n"
            "|                             |\n"
            "|  The Rifts claimed another  |\n"
            "|          soul.              |\n"
            "|                             |\n"
            "+-----------------------------+\n\n",
            pd_name, pd_level, pd_killer);
        message("system", pd_stone, this_object());
        internal_remove();
        return;
    }
    message("password", "Password: ", this_object());
    if(__Client) input_to("get_password");
    else input_to("get_password", I_NOECHO | I_NOESC);
  } 
 
static void get_password(string str) { 
    if(!str || str == "") { 
        message("system", "\nYou must enter a password.  Try again later.\n", 
          this_object()); 
        internal_remove();
        return; 
      } 
    if(!check_password(str)) { 
        message("system", "\nInvalid password.\n", this_object()); 
        if(++__CrackCount > MAX_PASSWORD_TRIES) { 
            message("system", "No more attempts allowed.\n", this_object()); 
            internal_remove();
            return; 
          } 
        log_file("watch/logon", sprintf("%s from %s\n", __Name, query_ip_number())); 
        message("password", "Password: ", this_object());
        if(__Client) input_to("get_password");
        else input_to("get_password", I_NOECHO | I_NOESC);
        return; 
      } 
    if(!__CopyExists) exec_user();
    else boot_copy(); 
  } 
 
static private int locked_access() { 
    int i; 
    
    if((int)BANISH_D->is_guest(__Name)) return 1; 
    i = sizeof(LOCKED_ACCESS_ALLOWED); 
    while(i--) if(member_group(__Name, LOCKED_ACCESS_ALLOWED[i])) return 1; 
    return 0; 
  } 
 
static private int check_password(string str) { 
    string pass; 
 
    if((pass = (string)__Player->query_password()) != crypt(str, pass)) return 0; 
    return valid_site(query_ip_number()); 
  } 
 
static private int valid_site(string ip) { 
    string a, b; 
    string *miens; 
    int i; 
 
    if(!(i = sizeof(miens = (string *)__Player->query_valid_sites()))) return 1; 
    while(i--) { 
        if(ip == miens[i]) return 1; 
        if(sscanf(miens[i], "%s.*s", a) && sscanf(ip, a+"%s", b)) return 1; 
      } 
    return 0; 
  } 
 
static private int boot_copy() { 
    if(interactive(__Player)) { 
        message("system", "\nThere currently exists an interactive copy of you.\n", 
          this_object()); 
        message("prompt", "Do you wish to take over this interactive copy? (y/n) ", 
          this_object()); 
        input_to("disconnect_copy", I_NORMAL); 
        return 1; 
      } 
    log_file("enter", sprintf("%s (exec): %s\n", __Name, ctime(time()))); 
    if(exec(__Player, this_object())) __Player->restart_heart(); 
    else message("system", "Problem reconnecting.\n", this_object()); 
    internal_remove();
    return 1; 
  } 
 
static void disconnect_copy(string str) { 
    object tmp; 
 
    if((str = lower_case(str)) == "" || str[0] != 'y') { 
        message("system", "\nThen please try again later!\n", this_object()); 
        internal_remove();
        return; 
      } 
    message("system", "You are being taken over by hostile aliens!", __Player); 
    exec(tmp = new(OB_USER), __Player); 
    exec(__Player, this_object()); 
    __Player->set_client(__Client);
    destruct(tmp); 
    message("system", "\nAllowing login.\n", __Player); 
    internal_remove();
  } 
 
static private void exec_user() { 
    if(MULTI_D->query_prevent_login(__Name)) { 
        internal_remove();
        return; 
      } 
    if(!exec(__Player, this_object())) { 
        message("system", "\Problem connecting.\n", this_object()); 
        __Player->remove();
        destruct(this_object());
        return; 
      } 
    __Player->set_client(__Client);
    catch(__Player->setup());
    destruct(this_object()); 
  } 
 
static void new_user(string str) { 
    if((str = lower_case(str)) == "" || str[0] != 'y') { 
        message("prompt", "\nOk, then enter the name you really want: ", this_object()); 
        __Player->remove();
        input_to("get_name"); 
        return; 
      } 
    log_file("new_players", sprintf("%s : %s : %s\n", query_ip_number(), __Name,  
      ctime(time()))); 
    message("password", "Please enter a password of at least 5 letters: ", 
      this_object()); 
    if(__Client) input_to("choose_password");
    else input_to("choose_password", I_NOECHO | I_NOESC);
  } 
 
static void choose_password(string str) { 
    if(strlen(str) < 5) { 
        message("system", "\nYour password must be at least 5 letters long.\n", 
          this_object()); 
        message("password", "Please enter another password: ", this_object()); 
        if(__Client) input_to("choose_password");
        else input_to("choose_password", I_NOECHO | I_NOESC);
      } 
    message("password", "\nPlease confirm your password choice: ", this_object()); 
    if(__Client) input_to("confirm_password", str);
    else input_to("confirm_password", I_NOECHO | I_NOESC, str);
  } 
 
static void confirm_password(string str2, string str1) { 
    if(str1 == str2) { 
        __Player->set_password(str2 = crypt(str2, 0)); 
        message("prompt", "\nPlease enter your gender (male or female): ", 
          this_object()); 
        input_to("choose_gender"); 
        return; 
      } 
    else { 
        message("password", "\nPassword entries do not match.  Enter a password: ", 
          this_object()); 
        if(__Client) input_to("choose_password");
        else input_to("choose_password", I_NOECHO | I_NOESC); 
        return; 
      } 
  } 
 
static void choose_gender(string str) { 
    if(str != "male" && str != "female") { 
        message("system", "\nCute, but pretend to be either male or female instead\n", 
          this_object()); 
        message("prompt", "Gender: ", this_object()); 
        input_to("choose_gender"); 
        return; 
      } 
    __Player->set_gender(str); 
    message("system", sprintf("You may format %s to appear however you want "
      "using alternative\ncapitalization, spaces, \"'\", or \"-\".\n", __CapName), 
        this_object());
    message("prompt", sprintf("Please enter a display name (default: %s): ", __CapName), this_object());
    input_to("choose_cap_name");
}

static void choose_cap_name(string str) {
    if(!str || str == "") str = capitalize(__CapName);
    if(!((int)BANISH_D->valid_cap_name(str, __Name))) {
        message("prompt", "Incorrect format.  Try again: ", this_object());
        input_to("choose_cap_name");
        return;
    }
    __Player->set_cap_name(capitalize(str));
    message("system", "\nEmail address (for account recovery, optional):\n",
      this_object());
    message("prompt", "Email: ", this_object());
    input_to("enter_email");
  }

static void enter_email(string str) {
    if(!str || str == "") str = "none";
    __Player->set_email(str); 
    message("prompt", "\nIf you do not mind, enter your real name (optional): ", 
      this_object()); 
    input_to("enter_real_name"); 
  } 
 
static void enter_real_name(string str) { 
    if(!str || str == "") str = "Unknown"; 
    __Player->set_rname(str); 
    log_file("enter", sprintf("%s (new player): %s\n", __Name, ctime(time()))); 
    exec_user(); 
  } 
 
/* ---------------- accounts (2026-11-21) ---------------- */

static private string strip_ws(string s) {
    int a, b;

    if(!s) return "";
    a = 0; b = strlen(s) - 1;
    while(a <= b && (s[a] == ' ' || s[a] == '\t' || s[a] == '\r')) a++;
    while(b >= a && (s[b] == ' ' || s[b] == '\t' || s[b] == '\r')) b--;
    return (a > b) ? "" : s[a..b];
}

static private void touch() {
    remove_call_out("idle");
    call_out("idle", LOGON_TIMEOUT);
}

static void account_password(string str) {
    touch();
    if(!str || str == "") {
        message("system", "\nYou must enter a password.  Try again later.\n",
          this_object());
        internal_remove();
        return;
    }
    if(!((int)ACCOUNT_D->check_password(__Name, str))) {
        message("system", "\nInvalid password.\n", this_object());
        log_file("watch/logon", sprintf("account %s from %s\n", __Name,
          query_ip_number()));
        if(++__CrackCount > MAX_PASSWORD_TRIES) {
            message("system", "No more attempts allowed.\n", this_object());
            internal_remove();
            return;
        }
        message("password", "Account password: ", this_object());
        if(__Client) input_to("account_password");
        else input_to("account_password", I_NOECHO | I_NOESC);
        return;
    }
    __Account = __Name;
    log_file("enter", sprintf("account %s (login): %s\n", __Account, ctime(time())));
    show_menu();
}

static void new_account(string str) {
    touch();
    if(!str || (str = lower_case(str)) == "" || str[0] != 'y') {
        message("prompt", "\nOk, then enter the name you really want: ", this_object());
        input_to("get_name");
        return;
    }
    message("password", "\nEnter an account password of at least 5 letters: ",
      this_object());
    if(__Client) input_to("choose_account_password");
    else input_to("choose_account_password", I_NOECHO | I_NOESC);
}

static void choose_account_password(string str) {
    touch();
    if(!str || strlen(str) < 5) {
        message("system", "\nYour password must be at least 5 letters long.\n",
          this_object());
        message("password", "Enter an account password: ", this_object());
        if(__Client) input_to("choose_account_password");
        else input_to("choose_account_password", I_NOECHO | I_NOESC);
        return;
    }
    message("password", "\nPlease confirm your password choice: ", this_object());
    if(__Client) input_to("confirm_account_password", str);
    else input_to("confirm_account_password", I_NOECHO | I_NOESC, str);
}

static void confirm_account_password(string str2, string str1) {
    touch();
    if(str1 != str2) {
        message("password", "\nPassword entries do not match.  Enter a password: ",
          this_object());
        if(__Client) input_to("choose_account_password");
        else input_to("choose_account_password", I_NOECHO | I_NOESC);
        return;
    }
    if(!((int)ACCOUNT_D->create_account(__Name, crypt(str2, 0)))) {
        message("system", "\nThat account could not be created. Please try "
          "another name.\n", this_object());
        message("prompt", "\nWhat name do you wish? ", this_object());
        input_to("get_name");
        return;
    }
    log_file("new_players", sprintf("%s : account %s : %s\n", query_ip_number(),
      __Name, ctime(time())));
    __Account = __Name;
    message("system", sprintf("\nAccount %s created. It has no characters yet.\n",
      capitalize(__Account)), this_object());
    /* chargenorder-20261207 (owner 2026-12-07): email is asked at account creation. */
    message("prompt", "Email address (seen only by staff; press Enter to skip): ", this_object());
    input_to("new_account_email");
}

/* chargenorder-20261207: an email needs one @ with text on both sides, a dot after it, no spaces and at most
   80 characters. Blank skips it. Stored on the account; new characters take it. */
static void new_account_email(string str) {
    string host;
    int at;

    touch();
    if(!str) str = "";
    str = strip_ws(str);
    if(str != "") {
        /* strsrch, not sscanf: sscanf counts %s matched even when a later literal fails (CLAUDE.md section 6). */
        at = strsrch(str, "@");
        host = (at > 0) ? str[at + 1..] : "";
        if(strlen(str) > 80 || strsrch(str, " ") != -1 || at < 1 || strsrch(host, "@") != -1 ||
           strsrch(host, ".") < 1 || host[strlen(host) - 1] == '.') {
            message("prompt", "That does not look like an email address. Email (or press Enter to skip): ",
              this_object());
            input_to("new_account_email");
            return;
        }
        ACCOUNT_D->set_email(__Account, str);
    }
    show_menu();
}

/* Ordered actions: the account's characters, then create and link while a
   slot is free, then quit. */
static private mixed *build_menu() {
    string *chars;
    mixed *acts;
    int i;

    chars = (string *)ACCOUNT_D->query_characters(__Account);
    if(!chars) chars = ({});
    acts = ({});
    for(i = 0; i < sizeof(chars); i++)
        acts += ({ ({ "enter", chars[i] }) });
    if(sizeof(chars) < (int)ACCOUNT_D->query_max_characters())
        acts += ({ ({ "new", 0 }), ({ "link", 0 }) });
    acts += ({ ({ "quit", 0 }) });
    return acts;
}

static private string menu_label(mixed *act) {
    switch(act[0]) {
    case "enter":
        return "Enter as " + capitalize(act[1]) +
          (user_exists(act[1]) ? "" : " (save file missing: ask staff)");
    case "new":  return "Create a new character";
    case "link": return "Link an existing character";
    case "quit": return "Quit";
    }
    return "?";
}

static private int account_full() {
    string *chars;

    chars = (string *)ACCOUNT_D->query_characters(__Account);
    if(!chars) chars = ({});
    return sizeof(chars) >= (int)ACCOUNT_D->query_max_characters();
}

static void show_menu() {
    string *chars;
    string txt;
    int i, max;

    touch();
    chars = (string *)ACCOUNT_D->query_characters(__Account);
    if(!chars) chars = ({});
    max = (int)ACCOUNT_D->query_max_characters();
    __Menu = build_menu();
    txt = sprintf("\n=== Account: %s ===\nCharacters: %d of %d\n",
      capitalize(__Account), sizeof(chars), max);
    if(sizeof(chars) >= max)
        txt += sprintf("All %d character slots are occupied, so no character can "
          "be created or linked.\n", max);
    txt += "\n";
    for(i = 0; i < sizeof(__Menu); i++)
        txt += sprintf("%d. %s\n", i + 1, menu_label(__Menu[i]));
    message("system", txt, this_object());
    message("prompt", "\nEnter a number: ", this_object());
    input_to("menu_choice");
}

/* Only a whole number shown on the menu is accepted. Anything else (blank,
   letters, out of range, trailing text) is refused and the menu is shown
   again; it is never taken as create, link or quit. The chosen action
   rechecks ownership and the slot limit when it runs. */
static void menu_choice(string str) {
    mixed *act;
    string tail;
    int n, k;

    touch();
    if(!str) str = "";
    str = strip_ws(str);
    if(!__Menu || !sizeof(__Menu)) { show_menu(); return; }
    n = 0;
    tail = "";
    k = sscanf(str, "%d%s", n, tail);
    if(str == "" || k < 1 || tail != "" || str[0] < '0' || str[0] > '9' ||
       n < 1 || n > sizeof(__Menu)) {
        message("system", sprintf("\n%s Please type a number from 1 to %d.\n",
          (str == "" ? "No option chosen." : "That is not an option."),
          sizeof(__Menu)), this_object());
        show_menu();
        return;
    }
    act = __Menu[n - 1];
    switch(act[0]) {
    case "quit":
        message("system", "\nGoodbye.\n", this_object());
        internal_remove();
        return;
    case "new":
        if(account_full()) {
            message("system", sprintf("\nAll %d character slots are occupied. "
              "Nothing was created.\n", (int)ACCOUNT_D->query_max_characters()),
              this_object());
            show_menu();
            return;
        }
        prompt_new_name();
        return;
    case "link":
        if(account_full()) {
            message("system", sprintf("\nAll %d character slots are occupied. "
              "Nothing was linked.\n", (int)ACCOUNT_D->query_max_characters()),
              this_object());
            show_menu();
            return;
        }
        message("system", "\n=== Link an existing character ===\nType 'cancel' "
          "to return to the menu.\n", this_object());
        message("prompt", "Character name: ", this_object());
        input_to("link_name");
        return;
    case "enter":
        select_character(act[1]);
        return;
    }
    show_menu();
}

static private void select_character(string ch) {
    if((string)ACCOUNT_D->owner_of(ch) != __Account) {
        message("system", "\nThat character is not on this account.\n", this_object());
        show_menu();
        return;
    }
    if(!user_exists(ch)) {
        message("system", sprintf("\n%s's save file is missing. Please ask staff.\n",
          capitalize(ch)), this_object());
        show_menu();
        return;
    }
    __Name = ch;
    __CapName = capitalize(ch);
    if((int)master()->is_locked() && !locked_access()) {
        message("news", read_file(LOCKED_NEWS), this_object());
        message("system", "\n    >>> Access denied <<<\n", this_object());
        internal_remove();
        return;
    }
    if(!((int)BANISH_D->allow_logon(__Name, query_ip_number()))) {
        message("news", read_file(BANISHED_NEWS), this_object());
        internal_remove();
        return;
    }
    __CopyExists = find_player(__Name) ? 1 : 0;
    __Player = (object)master()->player_object(__Name);
    if(!__Player) {
        message("system", "\nProblem loading that character. Please ask staff.\n",
          this_object());
        show_menu();
        return;
    }
    if((int)__Player->query_property("permanently_dead")) {
        message("system", sprintf("\n%s has died permanently.\n", capitalize(__Name)),
          this_object());
        if(!__CopyExists) destruct(__Player);
        __Player = 0;
        show_menu();
        return;
    }
    if(!valid_site(query_ip_number())) {
        message("system", "\nThat character may not log in from this site.\n",
          this_object());
        if(!__CopyExists) destruct(__Player);
        __Player = 0;
        show_menu();
        return;
    }
    /* The account password never stands in for a staff character's own
       password: privileges stay per character (groups.cfg + position). */
    if(privileged(__Player, __Name)) {
        message("password", sprintf("%s is a staff character. %s's own password: ",
          capitalize(__Name), capitalize(__Name)), this_object());
        if(__Client) input_to("staff_password");
        else input_to("staff_password", I_NOECHO | I_NOESC);
        return;
    }
    enter_character();
}

static private void enter_character() {
    log_file("enter", sprintf("%s (account %s): %s\n", __Name, __Account, ctime(time())));
    if(!__CopyExists) exec_user();
    else boot_copy();
}

/* Staff = a non-mortal position or membership in any security group. Read
   from the loaded save object (creatorp() needs an interactive user). */
static private int privileged(object ob, string nom) {
    mapping g;
    string *k;
    int i;

    if(!ob) return 1;
    if(member_array((string)ob->query_position(), MORTAL_POSITIONS) == -1) return 1;
    g = (mapping)master()->query_groups();
    if(!g) return 0;
    k = keys(g);
    for(i = 0; i < sizeof(k); i++)
        if(member_group(nom, k[i])) return 1;
    return 0;
}

static void staff_password(string str) {
    touch();
    if(!str || str == "" || !check_password(str)) {
        message("system", "\nInvalid password.\n", this_object());
        log_file("watch/logon", sprintf("%s (staff via account %s) from %s\n", __Name,
          __Account, query_ip_number()));
        if(!__CopyExists && __Player) destruct(__Player);
        __Player = 0;
        if(++__CrackCount > MAX_PASSWORD_TRIES) {
            message("system", "No more attempts allowed.\n", this_object());
            internal_remove();
            return;
        }
        show_menu();
        return;
    }
    enter_character();
}

static void link_name(string str) {
    string nom, own;

    touch();
    str = strip_ws(str);
    if(str == "" || lower_case(str) == "cancel") { show_menu(); return; }
    if(account_full()) {
        message("system", "\nAll character slots are occupied. Nothing was linked.\n",
          this_object());
        show_menu();
        return;
    }
    nom = convert_name(str);
    if(!user_exists(nom)) {
        message("system", sprintf("\nThere is no character named %s.\n",
          capitalize(nom)), this_object());
        show_menu();
        return;
    }
    if(own = (string)ACCOUNT_D->owner_of(nom)) {
        message("system", (own == __Account) ? "\nThat character is already on this account.\n"
          : "\nThat character belongs to another account.\n", this_object());
        show_menu();
        return;
    }
    message("password", sprintf("%s's password: ", capitalize(nom)), this_object());
    if(__Client) input_to("link_password", 0, nom);
    else input_to("link_password", I_NOECHO | I_NOESC, nom);
}

/* Checks the character's own password against its save. Nothing is written to
   the character: the loaded copy is destructed (destruct does not save). */
static void link_password(string str, string nom) {
    object ob;
    string pass, keep;
    int online, ok, dead;

    touch();
    /* Already loaded (playing, link-dead, or held by another login session):
       use it but never destruct it. */
    online = (find_player(nom) || find_object("/secure/save/users/" + nom[0..0] + "/" + nom)) ? 1 : 0;
    keep = __Name;
    __Name = nom;                       /* master()->player_object() checks query_name() */
    ob = (object)master()->player_object(nom);
    __Name = keep;
    ok = 0; dead = 0;
    if(ob) {
        pass = (string)ob->query_password();
        ok = (str && str != "" && pass && crypt(str, pass) == pass);
        dead = (int)ob->query_property("permanently_dead");
        if(!online) destruct(ob);
    }
    if(!ok) {
        message("system", "\nWrong password. Nothing was linked.\n", this_object());
        log_file("watch/logon", sprintf("link %s to account %s from %s\n", nom,
          __Account, query_ip_number()));
        if(++__LinkFails >= MAX_PASSWORD_TRIES) {
            message("system", "No more attempts allowed.\n", this_object());
            internal_remove();
            return;
        }
        show_menu();
        return;
    }
    if(dead) {
        message("system", sprintf("\n%s has died permanently and cannot be linked.\n",
          capitalize(nom)), this_object());
        show_menu();
        return;
    }
    if(!((int)ACCOUNT_D->link_character(__Account, nom))) {
        message("system", "\nThat character could not be linked. Nothing changed.\n",
          this_object());
        show_menu();
        return;
    }
    message("system", sprintf("\n%s is now on this account. From now on, log in "
      "with the account name to play %s.\n", capitalize(nom), capitalize(nom)), this_object());
    show_menu();
}

static private void prompt_new_name() {
    message("system", "\n=== New Character ===\nType 'cancel' at any prompt "
      "to return to the menu.\n", this_object());
    message("prompt", "Character name: ", this_object());
    input_to("new_char_name");
}

static private void cancel_creation() {
    if(__NewName) ACCOUNT_D->release_name(__NewName, __Account);
    __NewName = 0; __NewCap = 0;
    message("system", "\nCharacter creation cancelled. Nothing was saved.\n",
      this_object());
    show_menu();
}

static void new_char_name(string str) {
    string nom, why;

    touch();
    if(!str) str = "";
    str = strip_ws(str);
    if(str == "" || lower_case(str) == "cancel") { cancel_creation(); return; }
    nom = convert_name(str);
    if(!((int)BANISH_D->valid_name(nom))) {
        message("system", sprintf("\n%s is not a valid name choice for %s.\n"
          "Names must be alphabetic characters no longer than %d letters,\n"
          "and no less than %d letters.\n", capitalize(nom), mud_name(),
          MAX_USER_NAME_LENGTH, MIN_USER_NAME_LENGTH), this_object());
        message("prompt", "Character name: ", this_object());
        input_to("new_char_name");
        return;
    }
    if(!((int)BANISH_D->allow_logon(nom, query_ip_number()))) {
        message("system", "\nThat name is not available.\n", this_object());
        message("prompt", "Character name: ", this_object());
        input_to("new_char_name");
        return;
    }
    if(why = (string)ACCOUNT_D->name_available(nom, __Account)) {
        message("system", "\n" + why + "\n", this_object());
        message("prompt", "Character name: ", this_object());
        input_to("new_char_name");
        return;
    }
    if(!((int)ACCOUNT_D->reserve_name(nom, __Account))) {
        message("system", "\nThat name is not available right now.\n", this_object());
        message("prompt", "Character name: ", this_object());
        input_to("new_char_name");
        return;
    }
    __NewName = nom;
    __NewCap = str;
    message("prompt", sprintf("Create a character named %s? (y/n, or cancel) ",
      capitalize(nom)), this_object());
    input_to("new_char_confirm");
}

static void new_char_confirm(string str) {
    touch();
    if(!str) str = "";
    str = lower_case(strip_ws(str));
    if(str == "cancel") { cancel_creation(); return; }
    if(str == "" || str[0] != 'y') {
        ACCOUNT_D->release_name(__NewName, __Account);
        __NewName = 0;
        message("prompt", "\nThen type the name you want (or cancel): ", this_object());
        input_to("new_char_name");
        return;
    }
    /* chargenorder-20261207: male or female is chosen in the creation room, after the roll. */
    message("system", sprintf("You may format %s to appear however you want "
      "using alternative\ncapitalization, spaces, \"'\", or \"-\".\n",
      capitalize(__NewName)), this_object());
    message("prompt", sprintf("Display name (default: %s, or cancel): ",
      capitalize(__NewCap)), this_object());
    input_to("new_char_cap");
}

static void new_char_cap(string str) {
    touch();
    if(!str) str = "";
    str = strip_ws(str);
    if(lower_case(str) == "cancel") { cancel_creation(); return; }
    if(str == "") str = capitalize(__NewCap);
    if(!((int)BANISH_D->valid_cap_name(str, __NewName))) {
        message("prompt", "Incorrect format. Try again (or cancel): ", this_object());
        input_to("new_char_cap");
        return;
    }
    __NewCap = capitalize(str);
    finish_new_character();
}

/* Writes the new character's save, links it to the account, then hands it to
   the normal entry path (setup() sends a character with no race to the
   existing creation rooms). If anything fails the menu comes back and no
   half-made character is left on the account. */
static private void finish_new_character() {
    string *chars;
    string pass;

    chars = (string *)ACCOUNT_D->query_characters(__Account);
    if(sizeof(chars) >= (int)ACCOUNT_D->query_max_characters() ||
       user_exists(__NewName) || ACCOUNT_D->owner_of(__NewName)) {
        message("system", "\nThat character can no longer be created.\n", this_object());
        cancel_creation();
        return;
    }
    pass = (string)ACCOUNT_D->new_character_password(__Account);
    if(!pass) { cancel_creation(); return; }
    __Name = __NewName;
    __CapName = __NewCap;
    __CopyExists = 0;
    __Player = (object)master()->player_object(__Name);
    if(!__Player) {
        message("system", "\nProblem creating that character.\n", this_object());
        cancel_creation();
        return;
    }
    /* chargenorder-20261207: gender is chosen in the creation room after the roll; the email is the account's. */
    __Player->set_cap_name(__NewCap);
    __Player->set_email((string)ACCOUNT_D->query_email(__Account) || "none");
    __Player->set_rname("Unknown");
    __Player->set_password(pass);          /* writes the save */
    if(!user_exists(__Name)) {
        message("system", "\nThe character could not be saved.\n", this_object());
        destruct(__Player);
        __Player = 0;
        cancel_creation();
        return;
    }
    if(!((int)ACCOUNT_D->add_character(__Account, __Name))) {
        message("system", "\nThe character could not be added to the account.\n",
          this_object());
        destruct(__Player);
        __Player = 0;
        ACCOUNT_D->discard_unlinked_save(__Name, __Account);
        cancel_creation();
        return;
    }
    log_file("enter", sprintf("%s (new character, account %s): %s\n", __Name,
      __Account, ctime(time())));
    __NewName = 0;
    exec_user();
}

static void idle() { 
    receive("\nLogin timed out.\n");
    internal_remove();
  } 
 
void receive_message(string cl, string msg) { 
    if(__Client) receive("<"+cl+">"+msg+"\n");
    else receive(msg);
  } 

static private void internal_remove() {
    if(__Player && !__CopyExists) destruct(__Player);
    destruct(this_object());
}

void remove() {
    internal_remove();
}

static int register_client() {
    string client, ver;

    if(sscanf(__Client, "%s/%s", client, ver) != 2) ver = 0;
    if(member_array(__Client, SUPPORTED_CLIENTS) == -1) {
        receive("<protocol>"+implode(SUPPORTED_CLIENTS, ",")+"\n");
        input_to("input_protocol");
        return 0;
    }
    receive("<connect>\n");
    return 1;
}

static void input_protocol(string str) {
    string str_class, client;

    if(sscanf(str, "<%s>%s", str_class, client) != 2  || str_class != "protocol" ||
      member_array(client, SUPPORTED_CLIENTS) == -1 || client == "none")
        __Client = 0;
    else __Client = client;
    if(__Client) receive("<connect>\n");
    continue_login();
}

string query_name() {
    if(!interactive(this_object())) return 0;
    else if(__Name) return __Name;
    else return "";
}

string query_CapName() {
    string tmp;

    tmp = query_name();
    return (tmp ? capitalize(tmp) : "");
}
