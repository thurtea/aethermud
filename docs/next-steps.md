# Next steps

Owner, in order:
1. Everyone logged out, then: ./mud.sh restart (loads the 48 changed lib files: 1 s combat, criticals, roll with
   punch, two spells, modern-driver fixes). Then ./studio.sh, Error log: should be empty.
2. Commit: git add -A && git commit (today's doc updates; lib and website are already in 887864f).
3. VPS, by hand (docs/website-login.md): copy dist/www/index.html, dist/www/assets/AetherMUD.jpeg,
   dist/www/assets/favicon.ico and the folder dist/www/members/ into the web folder.
4. VPS: remove the old chargen, roadmap, staff, studio, admin, apprentice, coding, domain, qcs and roleplay .html,
   main.css and downloads/.
5. VPS: htpasswd users (docs/website-login/htpasswd.md), then the nginx or Apache steps in docs/website-login.md.
6. From here: docs/website-login/check_site.sh https://<site>; every line PASS. Log in once at /members/.
7. Optional: remove the old build output in dist/www listed in docs/website-login.md.
8. Studio 2.0.1 on Windows and Mac (members/downloads/studio/README.md); send the transcripts.
