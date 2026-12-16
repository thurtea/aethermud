/*    /secure/daemon/account_d.c
 *    Player accounts: one account name + password owning up to MAX_CHARS
 *    characters. Created 2026-11-21 (accounts-20261121).
 *
 *    - One save file per account: /secure/save/player_accounts/<a>/<name>.o
 *      holding the account name, its crypted password, its character list
 *      and the creation time. Character saves stay where they always were
 *      (/secure/save/users/) and are not modified by this daemon.
 *    - The character -> account index is rebuilt from those files when the
 *      daemon loads, so the account files are the only source of truth.
 *    - Characters that are not on any account ("legacy" characters, e.g.
 *      every character made before accounts existed) are left alone: they
 *      keep logging in by character name and password exactly as before.
 *      Nothing here links, migrates, renames or deletes an existing save.
 *    - Every call that changes or reveals account data is only accepted
 *      from the login object (/secure/std/login).
 */

#include <dirs.h>

#define ACCT_DIR      (DIR_DATA + "/player_accounts")
#define LOGIN_OB      "/secure/std/login"
#define MAX_CHARS     5
#define RESERVE_TIME  600

/* Saved per account (restore_object/save_object). */
string AccountName;
string Password;
string *Characters;
int Created;
string Email;      /* chargenorder-20261207: asked at account creation; 0 when skipped */

static mapping __Owner;      /* character name -> account name */
static mapping __Reserved;   /* name -> ({ account, time }) while a character is being made */

void create();
int query_max_characters();
int account_exists(string a);
string owner_of(string ch);
string *query_characters(string a);
int check_password(string a, string pass);
string new_character_password(string a);
int create_account(string a, string crypted);
string name_available(string ch, string a);
int reserve_name(string ch, string a);
void release_name(string ch, string a);
int add_character(string a, string ch);
int link_character(string a, string ch);
int discard_unlinked_save(string ch, string a);
int set_email(string a, string e);
string query_email(string a);

private int from_login() {
    return previous_object() && base_name(previous_object()) == LOGIN_OB;
}

private string acct_dir(string a) { return ACCT_DIR + "/" + a[0..0]; }
private string acct_file(string a) { return acct_dir(a) + "/" + a; }

private void clear_vars() {
    AccountName = 0; Password = 0; Characters = ({}); Created = 0; Email = 0;
}

private int load_account(string a) {
    string f;

    clear_vars();
    if(!a || a == "" || a[0] < 'a' || a[0] > 'z') return 0;
    f = acct_file(a);
    if(file_size(f + __SAVE_EXTENSION__) < 1) return 0;
    if(!unguarded((: restore_object, f :))) { clear_vars(); return 0; }
    if(!Characters) Characters = ({});
    return AccountName == a;
}

private int save_account() {
    string d, f;

    d = acct_dir(AccountName);
    f = acct_file(AccountName);
    if(file_size(ACCT_DIR) != -2) unguarded((: mkdir, ACCT_DIR :));
    if(file_size(d) != -2) unguarded((: mkdir, d :));
    if(catch(unguarded((: save_object, f :)))) return 0;
    return file_size(f + __SAVE_EXTENSION__) > 0;
}

private void rebuild_index() {
    mixed *letters;
    string *files;
    string a;
    int i, j, k;

    __Owner = ([]);
    letters = get_dir(ACCT_DIR + "/");
    if(!letters) return;
    for(i = 0; i < sizeof(letters); i++) {
        if(!stringp(letters[i]) || letters[i] == "." || letters[i] == "..") continue;
        if(file_size(ACCT_DIR + "/" + letters[i]) != -2) continue;
        files = get_dir(ACCT_DIR + "/" + letters[i] + "/*" + __SAVE_EXTENSION__);
        if(!files) continue;
        for(j = 0; j < sizeof(files); j++) {
            a = files[j][0..strlen(files[j]) - strlen(__SAVE_EXTENSION__) - 1];
            if(!load_account(a)) continue;
            for(k = 0; k < sizeof(Characters); k++)
                if(stringp(Characters[k])) __Owner[Characters[k]] = a;
        }
    }
    clear_vars();
}

void create() {
    __Reserved = ([]);
    clear_vars();
    rebuild_index();
}

int query_max_characters() { return MAX_CHARS; }

int account_exists(string a) {
    int r;

    if(!a) return 0;
    r = load_account(a);
    clear_vars();
    return r;
}

string owner_of(string ch) {
    if(!ch || !__Owner) return 0;
    return __Owner[ch];
}

string *query_characters(string a) {
    string *r;

    if(!load_account(a)) return ({});
    r = Characters + ({});
    clear_vars();
    return r;
}

int check_password(string a, string pass) {
    int r;

    if(!from_login() || !pass || pass == "") return 0;
    if(!load_account(a)) return 0;
    r = (Password && crypt(pass, Password) == Password);
    clear_vars();
    return r;
}

/* The crypted account password, written into a new character's save so the
   save is never left without a password. Login object only. */
string new_character_password(string a) {
    string r;

    if(!from_login()) return 0;
    if(!load_account(a)) return 0;
    r = Password;
    clear_vars();
    return r;
}

int create_account(string a, string crypted) {
    if(!from_login() || !a || !crypted || crypted == "") return 0;
    if(account_exists(a) || user_exists(a) || owner_of(a)) return 0;
    if(__Reserved[a] && __Reserved[a][1] + RESERVE_TIME > time()) return 0;
    clear_vars();
    AccountName = a;
    Password = crypted;
    Characters = ({});
    Created = time();
    if(!save_account()) { clear_vars(); return 0; }
    clear_vars();
    log_file("accounts", sprintf("%s created account %s\n", ctime(time()), a));
    return 1;
}

/* 0 when ch can be used as a new character name on account a, else why not. */
string name_available(string ch, string a) {
    if(!ch || ch == "") return "Please enter a name.";
    if(user_exists(ch) || owner_of(ch)) return "That name is already taken.";
    if(ch != a && account_exists(ch)) return "That name is already taken.";
    if(__Reserved[ch] && __Reserved[ch][0] != a &&
       __Reserved[ch][1] + RESERVE_TIME > time())
        return "Someone is creating a character with that name right now.";
    return 0;
}

int reserve_name(string ch, string a) {
    if(!from_login() || name_available(ch, a)) return 0;
    __Reserved[ch] = ({ a, time() });
    return 1;
}

void release_name(string ch, string a) {
    if(!from_login() || !ch || !__Reserved[ch]) return;
    if(__Reserved[ch][0] == a) map_delete(__Reserved, ch);
}

/* Append ch to account a and write the account file. save_object writes a
   .tmp file and renames it, so a failed write leaves the previous file in
   place; the file is read back and compared, and the in-memory index only
   changes when the new list is really on disk. */
private int append_character(string a, string ch, string why) {
    string *want;

    if(!a || !ch || !user_exists(ch) || owner_of(ch)) return 0;
    if(!load_account(a)) return 0;
    if(sizeof(Characters) >= MAX_CHARS) { clear_vars(); return 0; }
    want = Characters + ({ ch });
    Characters = want;
    save_account();
    if(!load_account(a) || sizeof(Characters) != sizeof(want) ||
       Characters[sizeof(Characters) - 1] != ch) {
        clear_vars();
        log_file("accounts", sprintf("%s account %s: FAILED to write %s %s\n",
          ctime(time()), a, why, ch));
        return 0;
    }
    clear_vars();
    __Owner[ch] = a;
    map_delete(__Reserved, ch);
    log_file("accounts", sprintf("%s account %s %s %s\n", ctime(time()), a, why, ch));
    return 1;
}

/* A character this login session has just created. */
int add_character(string a, string ch) {
    if(!from_login()) return 0;
    return append_character(a, ch, "added new character");
}

/* An existing character on no account; the login object has already checked
   that character's own password. Nothing in the character save is changed. */
int link_character(string a, string ch) {
    if(!from_login()) return 0;
    if(ch != a && account_exists(ch)) return 0;
    return append_character(a, ch, "linked existing character");
}

/* Only for a save this login session has just written and could not link:
   removes it if it is on no account and the name is reserved by account a. */
int discard_unlinked_save(string ch, string a) {
    string f;

    if(!from_login() || !ch || owner_of(ch)) return 0;
    if(!__Reserved[ch] || __Reserved[ch][0] != a) return 0;
    f = DIR_USERS + "/" + ch[0..0] + "/" + ch + __SAVE_EXTENSION__;
    if(file_size(f) < 0) return 0;
    unguarded((: rm, f :));
    map_delete(__Reserved, ch);
    log_file("accounts", sprintf("%s account %s: discarded unlinked new save %s\n", ctime(time()), a, ch));
    return file_size(f) < 0;
}

/* chargenorder-20261207: the account's email address (owner 2026-12-07: asked at account creation). Login only. */
int set_email(string a, string e) {
    int r;

    if(!from_login() || !load_account(a)) return 0;
    Email = e;
    r = save_account();
    clear_vars();
    return r;
}

string query_email(string a) {
    string r;

    if(!from_login() || !load_account(a)) return 0;
    r = Email;
    clear_vars();
    return r;
}
