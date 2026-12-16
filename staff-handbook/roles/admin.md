# Admin

Position arch or head arch, who tag [Admin-Wiz] (`setrole <you> admin`; refused for a head arch, which it would
lower). Full admin and creator command paths: update, eval, clone, dest, stat, snoop, invis, trans, goto, warmboot,
rid, setrole, xmote, playerwipe, force and the related adm commands.

## Tools (all five granted on promotion and on relog if missing)
Staff of Demotion (`promote`, `demote`), Staff of Dominion (`dominate`, everything a domain wizard has, including
another player's stall), Staff of Creation (builder verbs, clone, purge, review; QCS needs it in inventory even for
admins), RP Skill Tool, Tattoo Gun.

## Staff changes
- `makewiz <player>`: online mortal to apprentice (Godling RCC, workroom, kit). Logged to /log/adm/makewiz.
- `setrole <player> <admin|domain|coding|rp>`: online wizard to a full role; admin->arch, domain->domain_wiz,
  coding->creator, rp->rp_wiz. Logged to /log/adm/setrole.
- `xmote <player> <position>` or `xmote <player> player`: online or offline, including demotion and head arch.
- Staff of Demotion menus: promote to a full role, demote to mortal (clears tools and tag).
Every rank change is logged to /log/adm/position_changes. Position is the source of truth.

## Changes to the live game
Built and tested in a private copy first. Installs are run only by the owner from the Tasks console, after everyone
has logged out; std/ and secure/ changes need a full stop and start, which the installer does itself. Never warmboot
in place of a restart. After an install, check log/errors and log/runtime.

## Read in game
help admin, help setrole, help makewiz, help xmote, help staff.
