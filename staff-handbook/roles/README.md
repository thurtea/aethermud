# Staff handbook by role

One page per role. Sources: the in-game help (/doc/help/wiz/staff, apprentice, kit, roleplay, domain, coding, admin,
setrole, makewiz), the staff tools in /domains/adm/wiz_tools/, and the www/ staff pages. Where a page and the code
disagree, the code wins and the page says so. Nothing here is a new rule.

| Role | Position | Who tag | Page |
|---|---|---|---|
| Apprentice, roleplay track | apprentice | [Apprentice] | [apprentice-roleplay.md](apprentice-roleplay.md) |
| Apprentice, coding track | apprentice | [Apprentice] | [apprentice-coding.md](apprentice-coding.md) |
| Apprentice, domain track | apprentice | [Apprentice] | [apprentice-domain.md](apprentice-domain.md) |
| Apprentice, admin | apprentice | [Apprentice] | [apprentice-admin.md](apprentice-admin.md) (no kit track yet) |
| Roleplay wizard | rp_wiz | [RP-Wiz] | [roleplay.md](roleplay.md) |
| Coding wizard | creator | [Coding-Wiz] | [coding.md](coding.md) |
| Domain wizard | domain_wiz | [Domain-Wiz] | [domain.md](domain.md) |
| Admin | arch (or head arch) | [Admin-Wiz] | [admin.md](admin.md) |

Promotion path (help staff): `makewiz <player>` makes an apprentice with a kit; the apprentice picks a track in `kit`
and submits its task; a domain wizard reviews it (`dominate`, option 10); roleplay and coding work goes on to the
coding queue (`review`); the task is marked ready for setrole; an admin runs `setrole <player> <admin|domain|coding|rp>`.
"Ready for setrole" is only a flag. Every rank change is logged (/log/adm/setrole, /log/adm/position_changes).
