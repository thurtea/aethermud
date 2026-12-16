/* /daemon/studio_d.c
   studiostaff-20261126. One-time Studio login codes and applying an approved
   request. The plain code is returned once to the command and never stored.
   The driver has no SHA-256 efun (crypt() is salted MD5-crypt; hash.c is not
   an LPC efun). LPC ints are 64-bit, so every step is masked to 32 bits.
   Called only from /cmds/mortal/_studio. No eval of package text. */
#include <std.h>
#include <daemons.h>

inherit DAEMON;

#define CMD "/cmds/mortal/_studio"
#define STUDIO_DIR "/daemon/save/studio"
#define CODES STUDIO_DIR "/codes"
#define APPROVED STUDIO_DIR "/approved"
#define DONE STUDIO_DIR "/done"
#define MASK32 0xFFFFFFFF

private int m32(int x);
private int rotr(int x, int n);
private int ch32(int x, int y, int z);
private int maj32(int x, int y, int z);
private int ep0(int x);
private int ep1(int x);
private int sig0(int x);
private int sig1(int x);
private int *sha_k();
private string hex8(int x);
private void compress(int *state, int *blk, int off);
private string sha256_hex(string msg);
private int caller_ok(object who);
private void ensure_dirs();
private string read_text(string path);
private int write_text(string path, string body);
private void log_req(string name, string role, string op, string outcome);
private string pos_token(string pos);
private string role_of(object who);
private string domains_of(object who);
private int owns_domain(object who, string domain);
private string *allowed_ops(string role);
private string tool_for(string op);
private string make_code();
private string package_body(string text);
private mapping parse_package(string text);
private string perform(object who, string op, mapping args);

void create() {
    daemon::create();
    set_no_clean(1);
}

private int m32(int x) { return x & MASK32; }

private int rotr(int x, int n) {
    x = m32(x);
    return m32((x >> n) | (x << (32 - n)));
}

/* ~x would flip the high 32 bits of a 64-bit int. XOR keeps the 32-bit not. */
private int ch32(int x, int y, int z) {
    return m32((x & y) ^ ((x ^ MASK32) & z));
}

private int maj32(int x, int y, int z) {
    return m32((x & y) ^ (x & z) ^ (y & z));
}

private int ep0(int x) { return rotr(x, 2) ^ rotr(x, 13) ^ rotr(x, 22); }
private int ep1(int x) { return rotr(x, 6) ^ rotr(x, 11) ^ rotr(x, 25); }
private int sig0(int x) { return rotr(x, 7) ^ rotr(x, 18) ^ m32(x >> 3); }
private int sig1(int x) { return rotr(x, 17) ^ rotr(x, 19) ^ m32(x >> 10); }

private string hex8(int x) {
    string digits, out;
    int i, n;

    digits = "0123456789abcdef";
    out = "";
    x = m32(x);
    for(i = 0; i < 8; i++) {
        n = x & 15;
        out = digits[n..n] + out;
        x = x >> 4;
    }
    return out;
}

private int *sha_k() {
    return ({
        0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5,
        0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
        0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3,
        0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
        0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc,
        0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
        0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7,
        0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
        0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13,
        0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
        0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3,
        0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
        0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5,
        0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
        0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208,
        0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2
    });
}

private void compress(int *state, int *blk, int off) {
    int *w, *k;
    int i, a, b2, c, d, e, f, g, h, s0, s1, t1, t2, chv;

    w = allocate(64);
    k = sha_k();
    for(i = 0; i < 16; i++)
        w[i] = m32((blk[off + 4 * i] << 24) | (blk[off + 4 * i + 1] << 16) |
                   (blk[off + 4 * i + 2] << 8) | blk[off + 4 * i + 3]);
    for(i = 16; i < 64; i++) {
        s0 = sig0(w[i - 15]);
        s1 = sig1(w[i - 2]);
        w[i] = m32(w[i - 16] + s0 + w[i - 7] + s1);
    }
    a = state[0]; b2 = state[1]; c = state[2]; d = state[3];
    e = state[4]; f = state[5]; g = state[6]; h = state[7];
    for(i = 0; i < 64; i++) {
        chv = ch32(e, f, g);
        t1 = m32(h + ep1(e) + chv + k[i] + w[i]);
        t2 = m32(ep0(a) + maj32(a, b2, c));
        h = g; g = f; f = e; e = m32(d + t1);
        d = c; c = b2; b2 = a; a = m32(t1 + t2);
    }
    state[0] = m32(state[0] + a);
    state[1] = m32(state[1] + b2);
    state[2] = m32(state[2] + c);
    state[3] = m32(state[3] + d);
    state[4] = m32(state[4] + e);
    state[5] = m32(state[5] + f);
    state[6] = m32(state[6] + g);
    state[7] = m32(state[7] + h);
}

private string sha256_hex(string msg) {
    int *blk, *state;
    int n, i, bitlen, total;
    string out;

    if(!stringp(msg)) msg = "";
    n = strlen(msg);
    if(n > 4096) return "";
    blk = allocate(n + 72);
    for(i = 0; i < n; i++) blk[i] = msg[i] & 255;
    blk[n] = 0x80;
    i = n + 1;
    while((i % 64) != 56) { blk[i] = 0; i++; }
    bitlen = n * 8;
    blk[i] = 0; blk[i + 1] = 0; blk[i + 2] = 0; blk[i + 3] = 0;
    blk[i + 4] = (bitlen >> 24) & 255;
    blk[i + 5] = (bitlen >> 16) & 255;
    blk[i + 6] = (bitlen >> 8) & 255;
    blk[i + 7] = bitlen & 255;
    total = i + 8;
    state = ({ 0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a,
               0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19 });
    for(i = 0; i < total; i += 64) compress(state, blk, i);
    out = "";
    for(i = 0; i < 8; i++) out += hex8(state[i]);
    return out;
}

private int caller_ok(object who) {
    if(!who || who != this_player()) return 0;
    if(!previous_object()) return 0;
    return base_name(previous_object()) == CMD;
}

private void ensure_dirs() {
    unguarded((: mkdir, STUDIO_DIR :));
    unguarded((: mkdir, APPROVED :));
    unguarded((: mkdir, DONE :));
    unguarded((: mkdir, STUDIO_DIR + "/pending" :));
}

private string read_text(string path) {
    string t;

    t = unguarded((: read_file, path :));
    return stringp(t) ? t : "";
}

private int write_text(string path, string body) {
    int n;

    ensure_dirs();
    unguarded((: rm, path :));
    n = unguarded((: write_file, path, body :));
    return n > 0 || body == "";
}

private void log_req(string name, string role, string op, string outcome) {
    string ts, line;

    ts = ctime(time());
    if(strlen(ts) && ts[strlen(ts) - 1] == '\n') ts = ts[0..strlen(ts) - 2];
    if(!role || !strlen(role)) role = "-";
    line = ts + " " + name + " " + role + " " + op + " " + outcome + "\n";
    unguarded((: log_file, "studio_requests", line :));
}

private string pos_token(string pos) {
    if(!pos) return "";
    return replace_string(lower_case(pos), " ", "_");
}

private string role_of(object who) {
    string role;

    if(!who) return 0;
    role = position_to_wiz_role((string)who->query_position());
    return (role && strlen(role)) ? role : 0;
}

/* Exact directory names. The in-game menu lowercases them and misses
   Praxis, LoneStar and the other mixed-case domains. */
private int domain_dir(string name) {
    string *dirs;
    int i;

    if(!name || !strlen(name) || strsrch(name, "/") != -1) return 0;
    if(strsrch(name, ".") != -1) return 0;
    dirs = get_dir("/domains/");
    if(!dirs) return 0;
    for(i = 0; i < sizeof(dirs); i++)
        if(dirs[i] == name && file_size("/domains/" + name) == -2) return 1;
    return 0;
}

private int owns_domain(object who, string domain) {
    int ok;

    if(!domain_dir(domain)) return 0;
    if(admin_wizp(who)) return 1;
    if(file_size("/domains/" + domain + "/adm/access.c") < 0) return 0;
    ok = 0;
    catch(ok = (int)call_other("/domains/" + domain + "/adm/access",
        "check_access", who, "write_file",
        "/domains/" + domain + "/rooms/.studio", "write"));
    return ok;
}

private string domains_of(object who) {
    string *dirs, *own;
    int i;

    if(admin_wizp(who)) return "*";
    dirs = get_dir("/domains/");
    own = ({});
    if(dirs) {
        for(i = 0; i < sizeof(dirs); i++)
            if(owns_domain(who, dirs[i])) own += ({ dirs[i] });
    }
    if(!sizeof(own)) return "-";
    return implode(own, ",");
}

private string *allowed_ops(string role) {
    if(role == "admin")
        return ({ "skill.grant", "language.grant", "occ.assign", "domain.reset" });
    if(role == "rp")
        return ({ "skill.grant", "language.grant", "occ.assign" });
    if(role == "domain")
        return ({ "domain.reset" });
    return ({});
}

private string tool_for(string op) {
    if(op == "domain.reset") return "staff_of_dominion";
    if(op == "skill.grant" || op == "language.grant" || op == "occ.assign")
        return "rp_skill_tool";
    return 0;
}

private string make_code() {
    string alpha, code;
    int i, n;

    alpha = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    code = "";
    for(i = 0; i < 10; i++) {
        n = random(strlen(alpha));
        code += alpha[n..n];
        if(i == 4) code += "-";
    }
    return code;
}

private string save_code_line(object who, string code) {
    string *lines, *keep, hash, name, pos, role, domains, row;
    string hash2, name2, pos2, role2, dom2;
    int exp2, i;
    string text;

    name = (string)who->query_name();
    pos = pos_token((string)who->query_position());
    role = role_of(who);
    domains = domains_of(who);
    hash = sha256_hex(code);
    if(!hash || strlen(hash) != 64) return 0;
    text = read_text(CODES);
    lines = explode(text, "\n");
    keep = ({});
    for(i = 0; i < sizeof(lines); i++) {
        if(!strlen(lines[i])) continue;
        if(sscanf(lines[i], "%s %s %s %s %d %s",
                  hash2, name2, pos2, role2, exp2, dom2) == 6 && name2 == name)
            continue;
        keep += ({ lines[i] });
    }
    row = hash + " " + name + " " + pos + " " + role + " " +
        (time() + 300) + " " + domains;
    keep += ({ row });
    if(!write_text(CODES, implode(keep, "\n") + "\n")) return 0;
    return row;
}

string cmd_login(object who) {
    string code, role;

    if(!caller_ok(who)) return "Refused.";
    if(!creatorp(who) || !(role = role_of(who))) {
        log_req((string)who->query_name(), role_of(who), "login", "refused");
        return "Only staff can use studio.";
    }
    code = make_code();
    if(!save_code_line(who, code)) {
        log_req((string)who->query_name(), role, "login", "refused");
        return "The code could not be stored. Nothing was issued.";
    }
    log_req((string)who->query_name(), role, "login", "issued");
    return "Studio code: " + code + "\n"
        "It is valid for 5 minutes, single use, and only for you.\n"
        "Enter it in AetherMUD Studio. It will not be shown again.";
}

private string package_body(string text) {
    string *lines, body;
    int i;

    body = "";
    lines = explode(text, "\n");
    for(i = 0; i < sizeof(lines); i++) {
        if(!strlen(lines[i])) continue;
        if(strlen(lines[i]) >= 7 && lines[i][0..6] == "sha256 ") continue;
        body += lines[i] + "\n";
    }
    return body;
}

private mapping parse_package(string text) {
    mapping fields, args;
    string *lines, *parts, key, rest;
    int i;

    fields = ([]);
    args = ([]);
    lines = explode(text, "\n");
    for(i = 0; i < sizeof(lines); i++) {
        if(!strlen(lines[i])) continue;
        parts = explode(lines[i], " ") - ({ "" });
        if(sizeof(parts) < 2) continue;
        key = parts[0];
        rest = implode(parts[1..], " ");
        if(key == "arg" && sizeof(parts) >= 3)
            args[parts[1]] = implode(parts[2..], " ");
        else if(key != "arg")
            fields[key] = rest;
    }
    fields["args"] = args;
    return fields;
}

private string id_ok(string id) {
    int i, c;

    if(!id || strlen(id) != 16) return 0;
    for(i = 0; i < 16; i++) {
        c = id[i];
        if(!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return 0;
    }
    return id;
}

string cmd_requests(object who) {
    string *files, out, text, id;
    mapping pkg;
    int i;

    if(!caller_ok(who)) return "Refused.";
    if(!creatorp(who)) return "Only staff can use studio.";
    files = get_dir(APPROVED + "/");
    out = "Approved requests:";
    if(!files || !sizeof(files)) return out + " none.";
    for(i = 0; i < sizeof(files); i++) {
        id = id_ok(files[i]);
        if(!id) continue;
        text = read_text(APPROVED + "/" + id);
        pkg = parse_package(text);
        if(pkg["requester"] != (string)who->query_name()) continue;
        out += "\n" + id + " " + pkg["op"];
    }
    return out;
}

private string finish(string id, string text, string outcome) {
    write_text(DONE + "/" + id, package_body(text) + "outcome " + outcome + "\n");
    unguarded((: rm, APPROVED + "/" + id :));
    return outcome;
}

private string perform(object who, string op, mapping args) {
    object tgt;
    string skill, lang, why, *langs, domain;
    int pct, have, i, cnt, j;
    string *try_dirs, *files, rdir, base;
    object ob;
    mapping known, result;
    string *lines;

    if(op == "domain.reset") {
        domain = args["domain"];
        if(!domain_dir(domain)) return "no such domain";
        if(!owns_domain(who, domain)) return domain + " is outside your domain";
        try_dirs = ({ "/domains/" + domain + "/rooms",
                      "/domains/" + domain + "/room",
                      "/domains/" + domain + "/areas" });
        cnt = 0;
        for(i = 0; i < sizeof(try_dirs); i++) {
            rdir = try_dirs[i];
            if(file_size(rdir) != -2) continue;
            files = get_dir(rdir + "/");
            if(!files) continue;
            for(j = 0; j < sizeof(files); j++) {
                if(strlen(files[j]) < 3) continue;
                if(files[j][strlen(files[j]) - 2..] != ".c") continue;
                base = rdir + "/" + files[j][0..strlen(files[j]) - 3];
                ob = find_object(base);
                if(ob) { ob->reset(); cnt++; }
            }
        }
        return "Reset " + cnt + " loaded room(s) in " + domain + ".";
    }
    tgt = find_player(args["target"]);
    if(!tgt || !interactive(tgt)) return "the target is not online";
    if(op == "skill.grant") {
        skill = lower_case(args["skill"]);
        if(!mapp((mapping)RIFTS_SKILLS_D->query_rifts_skill(
              (string)RIFTS_SKILLS_D->normalize_skill(skill))))
            return "unknown skill";
        pct = to_int(args["pct"]);
        if(pct < 1 || pct > 98) return "percentage must be 1-98";
        RIFTS_SKILLS_D->grant_skill(tgt, skill, pct);
        RIFTS_SKILLS_D->set_skill_pct(tgt, skill, pct);
        tell_object(tgt, "An RP wizard has granted you: " + skill +
            " (" + pct + "%)\n");
        catch(log_file("rp_wizard/skills",
            (string)who->query_name() + " granted '" + skill + "' at " +
            pct + "% to " + (string)tgt->query_name() + ": " +
            ctime(time()) + "\n"));
        return "Granted " + skill + " at " + pct + "% to " +
            (string)tgt->query_cap_name() + ".";
    }
    if(op == "language.grant") {
        langs = (string *)LANGUAGE_D->query_all_languages();
        lang = 0;
        for(i = 0; i < sizeof(langs); i++)
            if(lower_case(langs[i]) == lower_case(args["language"])) lang = langs[i];
        if(!lang) return "unknown language";
        pct = to_int(args["pct"]);
        if(pct < 1 || pct > 98) return "percentage must be 1-98";
        known = (mapping)LANGUAGE_D->query_known(tgt);
        have = known ? known[lang] : 0;
        if(have >= pct)
            return (string)tgt->query_cap_name() + " already knows " + lang +
                " at " + have + ". Nothing was changed.";
        LANGUAGE_D->grant_language(tgt, lang, pct);
        tell_object(tgt, "An RP wizard has granted you the language: " +
            lang + " (" + pct + "%)\n");
        catch(log_file("rp_wizard/skills",
            (string)who->query_name() + " granted language '" + lang +
            "' at " + pct + "% to " + (string)tgt->query_name() + ": " +
            ctime(time()) + "\n"));
        return "Granted " + lang + " at " + pct + "% to " +
            (string)tgt->query_cap_name() + ".";
    }
    if(op == "occ.assign") {
        skill = lower_case(args["occ"]);
        why = (string)OCC_D->query_assign_refusal(skill, tgt);
        if(why) return why + " Nothing was changed.";
        result = (mapping)RIFTS_START_D->assign_occ(tgt, skill);
        if(!mapp(result) || !result["ok"]) {
            lines = mapp(result) ? (string *)result["lines"] : 0;
            return lines && sizeof(lines) ? implode(lines, "\n") :
                "OCC assignment failed. Nothing was changed.";
        }
        lines = (string *)result["player"];
        if(lines && sizeof(lines))
            tell_object(tgt, "An RP wizard has given you the " +
                capitalize(skill) + " OCC.\n" + implode(lines, "\n") + "\n");
        return "Assigned " + lower_case(args["occ"]) + " to " +
            (string)tgt->query_cap_name() + ".";
    }
    return "unknown operation";
}

string cmd_apply(object who, string id) {
    string text, body, got, role, op, tool, why, name;
    mapping pkg, args;
    string *expect, *ak;
    int i;

    if(!caller_ok(who)) return "Refused.";
    name = (string)who->query_name();
    role = role_of(who);
    id = id_ok(id);
    if(!id) {
        log_req(name, role, "apply", "refused");
        return "Refused: bad request id.";
    }
    if(!creatorp(who) || !role) {
        log_req(name, role, "apply", "refused");
        return "Only staff can use studio.";
    }
    text = read_text(APPROVED + "/" + id);
    if(!strlen(text)) {
        log_req(name, role, "apply", "refused");
        return "No approved request " + id + ".";
    }
    pkg = parse_package(text);
    body = package_body(text);
    got = sha256_hex(body);
    if(!got || got != pkg["sha256"]) {
        finish(id, text, "tampered");
        log_req(name, role, pkg["op"] ? pkg["op"] : "apply", "tampered");
        return "Refused: the package was tampered with.";
    }
    op = pkg["op"];
    if(pkg["requester"] != name) {
        finish(id, text, "wrong character");
        log_req(name, role, op, "refused");
        return "Refused: that request is not yours.";
    }
    expect = allowed_ops(role);
    if(member_array(op, expect) == -1) {
        finish(id, text, "rank");
        log_req(name, role, op, "refused rank");
        return "Refused: your current rank cannot " + op + ".";
    }
    tool = tool_for(op);
    if(!tool || !has_wiz_tool(who, tool)) {
        finish(id, text, "no tool");
        log_req(name, role, op, "refused tool");
        return "Refused: you do not hold the tool for " + op + ".";
    }
    args = pkg["args"];
    if(!mapp(args)) args = ([]);
    ak = keys(args);
    if(op == "skill.grant")
        expect = ({ "target", "skill", "pct" });
    else if(op == "language.grant")
        expect = ({ "target", "language", "pct" });
    else if(op == "occ.assign")
        expect = ({ "target", "occ" });
    else
        expect = ({ "domain" });
    if(sizeof(ak) != sizeof(expect)) {
        finish(id, text, "bad args");
        log_req(name, role, op, "refused");
        return "Refused: wrong arguments.";
    }
    for(i = 0; i < sizeof(expect); i++) {
        if(member_array(expect[i], ak) == -1 || !stringp(args[expect[i]]) ||
           !strlen(args[expect[i]])) {
            finish(id, text, "bad args");
            log_req(name, role, op, "refused");
            return "Refused: wrong arguments.";
        }
    }
    if(op == "domain.reset" && !owns_domain(who, args["domain"])) {
        finish(id, text, "outside domain");
        log_req(name, role, op, "refused domain");
        return "Refused: " + args["domain"] + " is outside your domain.";
    }
    why = perform(who, op, args);
    if(strsrch(why, "Granted ") != 0 && strsrch(why, "Assigned ") != 0 &&
       strsrch(why, "Reset ") != 0) {
        finish(id, text, "refused");
        log_req(name, role, op, "refused");
        return "Refused: " + why;
    }
    finish(id, text, "applied");
    log_req(name, role, op, "applied");
    return "Applied " + id + ": " + op + ". " + why;
}
