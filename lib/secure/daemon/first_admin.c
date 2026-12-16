/*    /secure/daemon/first_admin.c
 *    Decides whether the one-time first-administrator bootstrap is allowed.
 *    Used only by std/user.c set_position(). Created 2026-11-19.
 *
 *    The bootstrap is open only while the installation is uninitialized:
 *      - secure/cfg/groups.cfg still holds the "(SECURE) ADMIN" placeholder,
 *      - /secure/std/login.real exists (login.c is the login.cnf installer),
 *      - no character save file exists under DIR_USERS.
 *    The installer (login.cnf) closes all three when it finishes, so the
 *    bootstrap cannot be replayed afterwards.
 *
 *    playerwipe-20261201: a fourth condition, a one-time setup code. The
 *    player wipe (scripts/apply-playerwipe-20261201.sh) writes it to
 *    TOKEN_FILE and shows it only to the owner in the Tasks console; the
 *    installer asks for it before anything else, so the first person to
 *    connect cannot become the first administrator without it. The file is
 *    removed when the installer finishes.
 */

#include <dirs.h>
#include <cfg.h>
#include <objects.h>

#define TOKEN_FILE "/secure/save/first_admin.token"

int bootstrap_open();
int authorize(object target, object caller, string pos);
int check_token(string code);
void close_token();

/* Any character save at all means the MUD is initialized. */
private int any_user_save() {
    mixed *letters;
    string *saves;
    int i;

    letters = get_dir(DIR_USERS + "/");
    if(!letters) return 0;
    for(i = 0; i < sizeof(letters); i++) {
        if(!stringp(letters[i]) || letters[i] == "." || letters[i] == "..")
            continue;
        if(file_size(DIR_USERS + "/" + letters[i]) != -2) continue;
        saves = get_dir(DIR_USERS + "/" + letters[i] + "/*.o");
        if(saves && sizeof(saves)) return 1;
    }
    return 0;
}

/* Runs inside this daemon's own unguarded(), so only this /secure daemon's
   privileges are checked, not those of the player objects on the stack. */
private int check_state() {
    string groups;

    groups = read_file(CFG_GROUPS);
    if(!groups || strsrch(groups, "(SECURE) ADMIN") == -1) return 0;
    if(file_size("/secure/std/login.real") <= 0) return 0;
    if(any_user_save()) return 0;
    if(file_size(TOKEN_FILE) <= 0) return 0;
    return 1;
}

int bootstrap_open() { return unguarded((: check_state :)); }

/* target: the player object whose rank would change (the caller of this
   function); caller: the object that called target->set_position(). */
int authorize(object target, object caller, string pos) {
    string nom;

    if(pos != "head arch") return 0;
    if(!target || previous_object() != target) return 0;
    if(!caller || base_name(caller) != OB_LOGIN) return 0;
    /* The installer program (login.cnf loaded as login.c), not the normal
       login: only the installer defines these (static) functions, hence the
       include-static flag. */
    if(!function_exists("input_password", caller, 1) ||
       !function_exists("input_email", caller, 1)) return 0;
    nom = (string)target->query_name();
    if(!stringp(nom) || !strlen(nom)) return 0;
    if((string)caller->query_name() != nom) return 0;
    if(file_name(target) != DIR_USERS + "/" + nom[0..0] + "/" + nom) return 0;
    return bootstrap_open();
}

/* The installer program, and only it, may ask: the same test authorize() uses. */
private int installer_caller(object ob) {
    return ob && base_name(ob) == OB_LOGIN &&
        function_exists("input_password", ob, 1) && function_exists("input_email", ob, 1);
}

private string read_token() {
    string t;

    t = read_file(TOKEN_FILE);
    if(!t) return 0;
    t = replace_string(replace_string(replace_string(t, "\n", ""), "\r", ""), " ", "");
    return strlen(t) >= 8 ? upper_case(t) : 0;
}

/* 1 when code matches the one-time setup code. Never reveals the code. */
int check_token(string code) {
    string want;

    if(!installer_caller(previous_object()) || !stringp(code)) return 0;
    want = unguarded((: read_token :));
    if(!want) return 0;
    code = upper_case(replace_string(replace_string(code, " ", ""), "\r", ""));
    return code == want;
}

private void rm_token() { rm(TOKEN_FILE); }

/* Called by the installer when it has finished: the code can never be used again. */
void close_token() {
    if(!installer_caller(previous_object())) return;
    unguarded((: rm_token :));
}
