# Account and character creation: owner's requested behavior

Recorded 2026-11-20. This is a requested design, not a description of the current code
and not a claim about how the original game behaved. Nothing here is implemented yet.

## Requested flow

1. Create or log into an ACCOUNT with an account name and password.
2. After login, show a numbered character-selection menu: up to five character slots,
   plus a "New Character" option.
3. The account name and the first character's name may be the same, but creating an
   account must not create or pick a character automatically.
4. A new character chooses a starting region:
   - Americas -> Chi-Town
   - Europe -> New Camelot
   - Atlantis -> Splynn
5. Roll attributes: one initial roll plus five rerolls. Once the rerolls are used up,
   the last result is kept.
6. Choose Race/RCC.
7. Choose alignment.
8. Enter the world with the starting equipment and starting skills for that choice.
9. Additional skills are requested from an RP-Wizard in play.
10. Where the Race/RCC allows an OCC, the OCC is granted through an RP-Wizard, not
    chosen as a mandatory step of creation.

## Evidence notes

- The supplied Thurtest log stops at region selection. It does not show whether later
  creation steps run or are skipped; do not draw conclusions past that point.
- Thurtest must not be modified or completed on the owner's behalf.

## Constraints for the future work

- Existing accounts, characters, passwords and saved data must stay intact.
- Any account/save migration needs its own design, tests and recovery plan
  before anything touches /secure/save/users/.
