# Death, lives, dark cloak: proposals needing owner decisions (2026-11-22)
All numbers below are NEW proposals, not historical RiftsMUD values. Nothing is implemented yet.

## Current live behavior (inspected, std/user.c die(), cmds/mortal/_advance.c, daemon/quest_d.c)
- Rifts player with lives left: one life spent, no corpse, nothing lost, 1/4 HP or MDC restored,
  moved to the respawn room (respawn_room property, else start region), not the death room.
- 0 lives: corpse with all carried items, 10% XP lost, 10% credits dropped; at level 4 or higher
  the character is marked permanently_dead. THIS PERMANENT DEATH IS ALREADY LIVE and was never
  approved in this review.
- Lives: missing value initialized to 5 + (level - 1); +1 per level up to level 15 (_advance.c);
  quests can grant lives (quest_d grant_lives). No record of which levels already paid a life.

## Lives schedule (CONFIRMED by the owner 2026-11-22; candidate worktrees/lives-20261122)
Level 1: 5 lives. +1 at levels 2, 3, 4, 5 (9 lives at level 5). Then +1 at 8, 11, 14, 17, 20, ...
(every third level counted from 5, not multiples of three). A property records the highest level
already paid, so losing and regaining a level pays nothing. Existing characters keep their current
count (no retroactive rewrite) unless you approve a migration.

## Death and recovery (proposal)
1. On a death with lives left: corpse created at the death room; one life deducted and the death
   room recorded, both saved immediately; then the character is moved to a recovery room.
2. Recovery scene: 3 lines, 4 seconds apart (constant), "two people find you and patch you up".
   Progress is saved per step; a disconnect or restart resumes the scene, never re-deducts.
3. Return to the death room. If it no longer loads, the start room, and the player is told.
4. Scar: one entry added to the description per death, from a small list; the same scar text is
   never added twice.
DECISION A: what goes into the corpse? Today a death with lives keeps everything. Options:
  (1) everything carried and worn goes to the corpse (the player must loot it back),
  (2) only credits/a share, (3) nothing (the corpse is decorative). Recommend (1), as you described
  a lootable corpse, but it changes what players lose on every death.
DECISION B: zero lives. Keep, change or disable the live level-4 permanent death.
DECISION C: hazard on return. Recommend: if the death room is in sunlight for an unprotected
  vampire, return to the nearest sheltered room instead and say why; no invisible immunity.
DECISION D: vampires. Palladium vampires are only destroyed by specific means; should a vampire's
  death use this human rescue scene, or a separate "torpor" text? Recommend a separate text, same
  mechanics.

## Dark cloak and exposure (proposal)
- Item "A dark cloak", worn on the back/cloak slot; commands `raise hood`, `lower hood` (also
  `hood up` / `hood down`); the hood state is saved with the item.
- Protected only when worn AND hood raised. Carrying it, or any other cloak, does nothing.
- Exposure applies to secondary and wild vampires when: the room is outdoors (indoors 0), and it
  is day (the existing astronomy daemon), or raining there.
- Sunlight cadence: a warning, then 10% of maximum MDC every 6 seconds. Example: 160 MDC, about
  60 seconds from full to death. Configurable constants.
DECISION E: rooms with no indoors setting (most room files) count as SHELTERED until marked,
  so nobody dies in a room nobody classified. A list of unmarked outdoor-looking rooms follows.
DECISION F: rain. No weather system exists. Bounded proposal: a weather daemon with a raining
  flag per region (Praxis, Chi-Town, Splynn, ...), random spells of 10 to 30 minutes, read only
  by outdoor rooms; rain damage half the sunlight rate. Or postpone rain.
