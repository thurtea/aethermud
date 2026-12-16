# Companion system: design (Version 1)

Status: APPROVED by the owner 2026-11-19 as written. Answers: A = no XP for her kills; B = 10-minute cooldown; C = Mara Vey as described.
Goal: make the game enjoyable solo or with few players through recruitable NPC party members
(in the spirit of FFXI Trusts). Version 1 is a reliable **hireling**, not an autonomous character.
This is a new design, not a recalled RiftsMUD 2.1 feature.

| Stage | Behavior | State |
|---|---|---|
| V1 | follow, stay, attack a designated target, cease, status, dismiss/call; persists | this document |
| V2 | combat role, own equipment, limited self-preservation (retreat at low MDC) | later |
| V3 | personality, dialogue, relationship, training | later |
| V4 | recruitment through play, customization, progression, group-play rules | later |

## 1. The first companion (original character)

- **Mara Vey**: a human wilderness scout (existing OCC concept). She is a guide-for-hire from the
  Praxis outskirts, plain-spoken, and fights with a **vibro-knife** (`domains/Praxis/equipment/vibro_knife.c`,
  1d6 MD, `mdc_weapon`). A melee weapon avoids ammo handling in V1.
- Durability: NPC MDC pool through `set_stats("MDC", n)` / `"max_MDC"` (CLAUDE.md rule 15). The starting
  value is 40 MDC (it represents her armor) and will be tuned in testing.
- Level 1-3 equivalent. No spells, psionics or skills used in V1.
- Original name and text. Nothing copied from Palladium books or fan sites.

## 2. Files (all new; no existing file changes, except possibly one, see section 6)

| Path | Purpose |
|---|---|
| `/std/companion.c` | Base: inherits `MONSTER`. Owner name, mode (`follow`/`stay`), designated target, follow logic, obey-only-owner checks, state export/import. New file, so nothing already loaded inherits it. |
| `/domains/Praxis/companions/mara.c` | The companion: inherits `/std/companion`. Name, description, stats, weapon. |
| `/domains/Praxis/companions/obj/companion_token.c` | The neck token ("a brass companion token on a leather cord"). Worn as `necklace` on `head` (same pattern as `faction_amulet.c`). Holds the commands and the persisted state. |
| `/doc/help/user/companion` | Player help. |

## 3. Data model and save location

No new daemon and no new save file. **The token is the persistence mechanism:**
- The token implements `query_auto_load()` and returns `({ base_name, ([ state ]) })`. `std/user/autosave.c`
  already saves auto-load items with the player save (`/secure/save/users/<l>/<name>.o`) and restores
  them at login with `init_arg(state)`.
- The state mapping is `([ "owner": "<name>", "file": "/domains/Praxis/companions/mara", "mdc": n,
  "down_until": <time()> ])`.
- Auto-load items are skipped when a player dies (`user.c` death loop), so the token is never left on a corpse.
- The token can't be dropped or given (`set_prevent_drop`, a give/put guard). It is bound to the owner's
  name: in anyone else's inventory it does nothing and says so.
- Mode (follow/stay) and the target are NOT persisted. After login the companion always rejoins in follow mode.

## 4. Commands and permissions

One verb, added by the token (so only the token holder has it): `companion <sub>`.

| Command | Effect |
|---|---|
| `companion call` | Summon her to your room if she is not present (refused while she is down). |
| `companion follow` | Follow you from room to room. |
| `companion stay` | Stay in the current room. She does not follow, and does not fight unless attacked. |
| `companion attack <target>` | Attack that living target in the room. Nothing else is attacked. |
| `companion cease` | Stop fighting and clear the target. She keeps the current follow/stay mode. |
| `companion status` | Name, MDC, mode, target, and room if she is elsewhere. |
| `companion dismiss` | She leaves (object removed). State is kept on the token; `call` brings her back. |

- Only the bound owner can give orders. Anyone else gets "Mara only takes orders from <Owner>."
- Refused targets: the owner, herself, other players and their companions (no PvP through companions in V1),
  and NPCs marked as no-attack (shopkeepers, guides) through the existing properties. To check during implementation.
- Staff acquisition in V1: a creator clones the token and gives it to a player. The first player who holds an
  unbound token binds it. Recruitment through gameplay is V4.

## 5. Combat integration points

- Attack: `kill_ob(target)` / `attack_ob()` from `std/living/combat.c`, the same entry the trained hawk uses.
- Damage both ways goes through the existing monster combat path and `RIFTS_COMBAT_D->apply_rifts_damage`.
  To verify in implementation: that a monster's attack on a companion and the companion's attack both
  take that path. No changes to `rifts_combat.c` are planned.
- She never starts combat herself. Her heart beat only follows and checks the target. If something attacks
  her, normal NM3 retaliation applies (she defends herself). V1 does not make her defend the owner automatically.
- Combat end: when the target dies or leaves, she clears it and returns to her mode. In follow mode she
  rejoins the owner if they moved during the fight.
- XP and loot: she does not loot. **Open question A** below covers XP for kills.

## 6. Limits, ownership and lifecycle

| Situation | Behavior |
|---|---|
| Party size | One active companion per player in V1 (one token). Total per room is not limited in V1. |
| Owner moves (follow) | The heart beat (about 2 s) moves her to the owner's room with an arrival message. Teleports work too, because she follows the owner object, not exits. |
| She cannot enter a room | If `move()` fails, the owner is told "Mara cannot follow you there; she waits." and she switches to stay. |
| Owner far away, stay mode | She stays. `companion call` brings her. |
| Owner logs out or goes link-dead | Her state (MDC) is written to the token and she is removed. Nothing is left in the world. |
| Owner logs in | The token is restored and she rejoins about 2 s later, in follow mode. No duplicates: a token never creates a second companion while its own one exists. |
| She "dies" (MDC 0) | No corpse and no item loss. She is "knocked out and withdraws". The token records `down_until = now + 600` (10 min) and `call` is refused until then. She comes back at reduced MDC. |
| Owner dies | She is removed, like a logout. She can be called again after the owner returns. |
| Dismiss | She is removed and the state is kept. |
| Reboot/crash | Same as logout. A crash may lose the MDC changes since the last save, never the token. |

The possible exception to "no existing file changes": if logout does not give the token a hook to remove
her (for example `remove()` of auto-load items), one small, separately reviewed change to `std/user.c`'s quit
path may be needed. That would need a restart. I will look for a hook that needs no change first.

## 7. Minimal test plan (fixture, throwaway characters, the existing harness helpers)

1. Bind: a creator gives the token; the owner wears it; `companion call` puts Mara in the room. A second call does not duplicate her.
2. Follow: the owner walks 3 rooms; Mara arrives in each. `stay`: she remains while the owner leaves; `follow` + `call` reunite them.
3. Attack: `companion attack rat` makes her attack only the rat. Refusals: attacking the owner, a player, and a missing target.
4. Cease: mid-fight `cease` stops her attacks within a round.
5. Combat integration: a monster damages her MDC, she damages the monster, and the fight ends cleanly when either side drops.
6. Down: at MDC 0 there is no corpse, the token is marked down, and `call` is refused until the cooldown passes (set short in the fixture).
7. Persistence: quit, relogin. One Mara rejoins with the saved MDC; quitting leaves no stray Mara in the world.
8. Ownership: another player can't command her, and a token taken from someone else does nothing.
9. No runtime errors (excluding the known fixture-only soul parse lines).

## Open questions for the owner

- **A. XP:** should the owner get XP for kills Mara lands? (Recommendation: no XP for her kills in V1, to avoid
  AFK farming; the owner's own hits count as usual.)
- **B. Downed cooldown:** is 10 minutes OK?
- **C. Name/concept:** is Mara Vey, human wilderness scout with a vibro-knife, OK as the first companion?
