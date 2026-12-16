# Owner-approved current behavior

Explicit owner rules. Where these conflict with a recollection, these win for current work.
Record the discrepancy; do not silently change code to match a recollection.

## Tells and replies (owner correction 2026-11-17; deployed)
- All four forms ("X tells you:", "You tell X:", "X replies:", "You reply to X:") put BOLD BLUE on the
  prefix, including the colon, only.
- Reset immediately after the colon. The message body is plain.
- With color off, the output is plain.
- The prefix comes from `_tell.c`/`_reply.c` as `({ prefix, body })`, never from searching for a colon.

## Other standing rules (from CLAUDE.md)
- Room output order: description, exits, NPCs, objects. Smell/listen only on explicit command. No ambient messages.
- Exits bold green, radio green, minimal color elsewhere.

## Not approved without a separate decision
- Changes to item retention, rare-item drop-on-logout, or duplication rules.
- Housing/storage design.
- Changing the OOC color to red-and-white (current code is plain red; see feature-matrix.md).
