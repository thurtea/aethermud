# Website with a members login (2026-12-11)

Source: www/ (hand-written, no generator): www/index.html and www/members/. Built copy: dist/www. The server side is
staged in docs/website-login/ for the owner to apply by hand on the VPS. The repo does not say which web server the
VPS runs, so both are staged: nginx and Apache.

## What the site is now
- Public: index.html only. The AetherMUD picture (assets/AetherMUD.jpeg) and "An adventure is coming soon!". No
  links, no scripts, no outside fonts; it loads only the picture and assets/favicon.ico.
- Members (HTTP basic auth over HTTPS): /members/ index.html, play.html, roadmap.html, downloads.html, staff.html,
  building.html, studio.html, main.css, downloads/ (tester bundle and SHA256SUMS; studio/ with the four 2.0.1 builds,
  SHA256SUMS and README.md).
- Left out of the site (old public pages): chargen.html, roadmap.html, staff.html, studio.html, admin.html,
  apprentice.html, coding.html, domain.html, qcs.html, roleplay.html, main.css, downloads/ (the tester bundle and
  SHA256SUMS, studio/ 2.0.0 and 2.0.1 builds, README.md, SHA256SUMS). Their text is rewritten in members/ (play.html
  holds the old home page and chargen; staff.html holds admin, apprentice, coding, domain and roleplay; building.html
  holds qcs). The old files stay in www/ in the repo, unused; nothing was deleted.

## Files to copy to the VPS web folder (WEBROOT), keeping these paths
    dist/www/index.html
    dist/www/assets/AetherMUD.jpeg
    dist/www/assets/favicon.ico
    dist/www/members/            (the whole folder: 8 pages and main.css, downloads/ with 2 files, downloads/studio/ with 6)
Apache only, also: docs/website-login/apache-root.htaccess as WEBROOT/.htaccess and
docs/website-login/apache-members.htaccess as WEBROOT/members/.htaccess.

## Old files to remove from the VPS (in WEBROOT)
chargen.html roadmap.html staff.html studio.html admin.html apprentice.html coding.html domain.html qcs.html
roleplay.html main.css and the folder downloads/ (everything in it). The rules below answer 404 for them anyway.

## Old build output in dist/www for the owner to remove (left in place, not copied)
dist/www/{chargen,roadmap,staff,studio,admin,apprentice,coding,domain,qcs,roleplay}.html, dist/www/main.css,
dist/www/downloads/ (old layout; the 2.0.1 and tester files are copied into dist/www/members/downloads/),
dist/www/assets/{apple-touch-icon.png,favicon-16x16.png,favicon-32x32.png} (no longer used).

## nginx steps
1. sudo apt install apache2-utils (Fedora: httpd-tools) for htpasswd; make users per docs/website-login/htpasswd.md
   in /etc/nginx/aethermud.htpasswd.
2. Copy docs/website-login/nginx-aethermud.conf to /etc/nginx/conf.d/aethermud.conf; set SITE_NAME, the certificate
   paths and root (WEBROOT); remove or merge the site's old server blocks for the same name.
3. sudo nginx -t && sudo systemctl reload nginx

## Apache steps
1. htpasswd users per htpasswd.md in /etc/apache2/aethermud.htpasswd (Fedora: /etc/httpd/..., and fix the
   AuthUserFile line).
2. sudo a2enmod rewrite headers; in the site's HTTPS vhost: <Directory WEBROOT> AllowOverride All </Directory>.
3. Copy the two .htaccess files (above); sudo apachectl configtest && sudo systemctl reload apache2.

## Check (read-only, from any machine)
    docs/website-login/check_site.sh https://SITE_NAME
Pass: index 200, every /members/ address 401 without a login, old pages and /downloads/ 401, 403 or 404, plain HTTP
never asks for the password. Then open https://SITE_NAME/members/ in a browser and log in once.

## Known: the downloads contain the owner's username
Checked 2026-12-11: no page, CSS, README or SHA256SUMS in the new site holds a password, token, IP address or the
owner's username. The archives do: the tester bundle has it in 24 lib files and the driver binary (the owner's
wizard folder domains/wizards/<name>, a hawk NPC, help files, daemons and commands; 69 lines), and each Studio 2.0.1 build has it in
build paths and the default SSH user and project folder (6 lines; the "10.0.0.0" in them is a library version, not an
address). They sit behind the login only. Fix queued (finish list): a bundle that leaves that wizard folder out and
replaces the name, and Studio built without local paths and with no default user.
