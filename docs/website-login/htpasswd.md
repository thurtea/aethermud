# Members logins (htpasswd)

No password or hash is kept in the repo or in dist/www. The password file is made on the VPS, outside the web
folder, and only there.

Tool: `htpasswd` (Debian/Ubuntu: package apache2-utils; Fedora/RHEL: httpd-tools).

Pick the file for your web server:
- nginx: /etc/nginx/aethermud.htpasswd
- Apache (Debian/Ubuntu): /etc/apache2/aethermud.htpasswd; Apache (Fedora/RHEL): /etc/httpd/aethermud.htpasswd

First user (-c creates the file; use it only once, it overwrites an existing file). -B is bcrypt. htpasswd asks for
the password twice. It accepts an empty password, so always type a real one:

    sudo htpasswd -c -B /etc/nginx/aethermud.htpasswd FIRSTNAME

More users (no -c):

    sudo htpasswd -B /etc/nginx/aethermud.htpasswd OTHERNAME

Remove a user:

    sudo htpasswd -D /etc/nginx/aethermud.htpasswd OTHERNAME

Check that no user has an empty password (htpasswd -v asks for the password; an empty one must be refused):

    sudo htpasswd -v /etc/nginx/aethermud.htpasswd FIRSTNAME     # press Enter at the prompt: must say "password verification failed"

Lock the file down (nginx runs as www-data on Debian/Ubuntu, nginx on Fedora; Apache as www-data or apache):

    sudo chown root:www-data /etc/nginx/aethermud.htpasswd
    sudo chmod 640 /etc/nginx/aethermud.htpasswd

Use a login name that is not your game, SSH or VPS account name. Give each tester their own line, so one can be
removed without changing the others.
