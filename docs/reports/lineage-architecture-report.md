# Driver and mudlib lineage / architecture report

Written 2026-11-18 from the source tree (read-only). Paths are relative to the project root unless
they start with `/`, which means the LPC virtual root `nightmare3_fluffos_v2/lib/`.

Evidence levels: **Confirmed** = shown by byte comparison or by version strings in the running
binary. **Attributed** = stated in file headers (authors' own claims, not independently checked).
**Similarity** = shared names or patterns only. **Local** = added in this project.

## 1. Running driver

| Fact | Evidence | Level |
|---|---|---|
| The running binary is FluffOS `v2.9-ds2.08` | `strings nightmare3_fluffos_v2/bin/driver` contains `v2.9-ds2.08` and `FluffOS %s`; `fluffos-2.9-ds2.08/patchlevel.h` `PATCH_LEVEL "v2.9-ds2.08"` | Confirmed |
| It was built from the bundled source | Binary dated 2026-11-13 (rebuilt on this Fedora box per README); built with `./configure nm3` and the `.buildtools/gcc` wrapper | Confirmed (date/procedure), build reproducibility not re-verified |
| The bundled driver source is unmodified | `diff -rq` against `zip-files/nightmare3.zip`: no `.c`, `.h` or `.y` differences. Only `GNUmakefile` differs, plus 41 local-only files (configure/make output) | Confirmed |
| "ds" means a Dead Souls-maintained FluffOS 2.x release | Version suffix, `MudOS`/`FluffOS` strings, ChangeLog.fluffos, ChangeLog.fluffos-2.x | Attributed |
| Lineage MudOS to FluffOS 2.x | Source tree carries MudOS files (`build.MudOS`, `ChangeLog.old`, `MudOS_is_being_shut_down`) and FluffOS changelogs | Attributed (by changelogs) |

### Archived, not running

- `archive/fluffos-modern/`: an upstream FluffOS clone (README says tag `v2025.1205.0`; `.git/HEAD`
  = `1a3129777365051346527c2e5c398a79e525c192`), with `archive/lib-modern/`, `archive/bin-modern/`, and
  `archive/mud-modern.sh`. It is a paused port (`archive/driver-upgrade-notes.md`). Nothing in `mud.sh`
  or `bin/mudos.cfg` references it. It is not the running driver.
- `zip-files/`: other mudlib distributions (Dead Souls, LDMud, LIL, Lima, LPUniversity, Nightmare 3)
  kept for reference. Only `nightmare3.zip` is a confirmed ancestor of this tree.

## 2. Mudlib ancestry

### Confirmed base: the `nightmare3_fluffos_v2` package

`zip-files/nightmare3.zip` unpacks to `nightmare3_fluffos_v2/` with `lib/`, `fluffos-2.9-ds2.08/`,
`bin/mudos.cfg`, `INSTALL` (`./configure nm3`, port 2701) and `readme.old`. The live project keeps
the same top-level name and layout. Comparing `.c`/`.h` files outside saves, logs and tmp:

| Area | Unchanged from package | Modified | Added locally | Package-only |
|---|---|---|---|---|
| `secure/` | 188 | 24 | 6 | 0 |
| `std/` | 65 | 20 | 16 | 0 |
| `cmds/` | 155 | 34 | 151 | 0 |
| `daemon/` | 29 | 9 | 20 | 0 |
| `domains/` | 166 | 208 | 560 | 1 |
| other (`include`, `obj`, `realms`, `www`) | 3 | 4 | 17 | 0 |
| **Total** | **606** | **299** | **770** | **1** |

Conclusion: the security core (`secure/`) is almost entirely the package's code. The Rifts game is
mostly added files, plus heavy modification of the original domains (mainly Praxis).

### Attributed ancestry inside the package (file headers)

- Nightmare: `secure/daemon/master.c` "from Nightmare 3.3 ... created by Descartes of Borg 940910";
  `secure/daemon/shutdown.c` "from Nightmare 3.3"; `std/user/editor.c` "from Nightmare IV".
  Header counts across `std secure daemon cmds obj adm`: "Descartes of Borg" 213 files, "Nightmare Mudlib" 67,
  "Nightmare IV" 61, "Nightmare 3" 15, "TMI" 52 (TMI-derived code credited in headers).
- Dead Souls: the intermud-3 stack (`daemon/services.c`, `daemon/services/{finger,locate,tell,who,channel,ucache}.c`,
  `secure/std/client.c`, `secure/SimulEfun/identify.c`) carries Dead Souls headers. Every one of them
  is byte-identical to the package; `daemon/intermud.c` is package code modified locally. So the
  Dead Souls code came with the package and is not a separate local import.
- `doc/README` describes "documentation for MudOS, the Nightmare mudlib, and Nightmare LPMud".

### Similarities only (not claimed as ancestry)

- RiftsMUD 2.1's original lib was "custom-coded by the administrator" (owner-copied website text).
  Nothing in this tree is known to come from the original RiftsMUD code. Matching command and help
  names are reconstruction choices, not inherited code.
- The green power-armor HUD is recalled as "similar to Dead Souls HUDs". That is a similarity in the
  recollection, not code lineage.

### Unknown / unverified

- Exactly which Nightmare release the package's lib corresponds to: the headers mix 3.3 and IV.
- Who assembled the `nightmare3_fluffos_v2` package. The package files do not name a packager.

## 3. Local architecture (AetherMUD / Rifts layer)

Identity: `secure/include/config.h` `MUDLIB "AetherMUD"`, `MUDLIB_VERSION "2.1"`.

### Boot and security

- `/secure/daemon/master.c` (package, locally modified): `connect()` clones `OB_LOGIN`;
  `player_object()` loads the virtual `DIR_USERS/<l>/<name>` through `compile_object()`, which creates
  `OB_USER` and `restore_player()`s it. `privs_file()`, `valid_read`/`valid_write`, `check_access()`
  and `groups.cfg` implement privileges. Local addition (deployed): `save_all_users()`, called from
  `crash()` and the `shutdown()` sefun.
- Preload: `/secure/cfg/preload.cfg` (38 lines) loads the Rifts daemons below plus `/daemon/intermud`.
- `/secure/daemon/events.c`: 60-second `check_events()`; Armageddon when `uptime() > __RebootInterval*3600`
  (24, saved in `/daemon/save/events.o`); `/secure/daemon/shutdown.c` exits with code 42, and the
  `mud.sh _loop` restarts the driver on code 42 only.

### Rifts daemons (all local additions, all preloaded)

| Daemon | Size | Role (representative functions) |
|---|---|---|
| `/daemon/rifts.c` | 1900 lines | Races: `query_rifts_races`, `is_mdc_race`, `do_rifts_rolls`, `init_sdc`, `query_occ_eligible` |
| `/daemon/occ.c` | 2162 | OCCs and XP tables: `query_occs`, `query_occ_available`, `query_next_level_exp`, `xp_*` |
| `/daemon/rifts_start_d.c` | 1731 | Starting packages: `give_equip`, `deferred_wear_armor`, `auto_wear_power_armor`, `do_occ_skills`, `do_occ_spells` |
| `/daemon/rifts_skills.c` | 736 | `grant_skill`, `improve_skill`, `query_skills_by_category`, `query_hth_bonus` |
| `/daemon/rifts_spells_d.c` | 3892 | `query_spell`, `save_check`, `fx_*` effect handlers |
| `/daemon/rifts_psionics_d.c` | 1726 | `query_psionic`, `fx_telepathy`, `fx_tk`, ... |
| `/daemon/rifts_combat.c` | 1600 | `combat_round`, MDC/SDC armor fields, `roll_rifts_weapon_damage`, nets/entanglement |
| `/daemon/bionic_d.c` | 141 | `install_bionic`, `remove_bionic` |
| `/daemon/shop_d.c` | 446 | Player stalls (2026-11-16) |

### Inherited objects

- `std/user.c` (package, modified): room display order, color classes (`case "ooc": %^RED%^` at
  line 1509), tell/reply prefix rendering.
- `std/user/autosave.c` (modified): `rifts_pack_items`/`rifts_unpack_items`/`rifts_reequip` for kept
  items; `no_keep` items are not saved (`rifts_keep_item`, line 45).
- `std/living.c`, `std/living/body.c` (package): limbs, `equip_armour_to_limb`, `do_healing()` (NM3
  intoxication-based heal rate; no race modifier).
- `std/armour.c`, `std/weapon.c` (package, modified): wear/wield; GHD/metamorph sizing (`armour_fits_wearer`).
- Local bases: `std/rifts_npc.c` (dialogue/`add_response`), `std/rifts_pet.c` (hawk pets), `std/rifts_vehicle.c`.

### World

`domains/Praxis/` is the original NM3 town, reskinned and extended (Splynn under `areas/splynn/`).
Other domains: `chitown`, `LoneStar`, `NGR`, `newcamelot`, `tolkeen`, `Lazlo`, `Horton`, `PuertoAngel`,
`demon_plane`, `wizards`, plus `adm` (staff tools) and `Examples`.
