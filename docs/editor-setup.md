# Cursor setup for this project (owner request 2026-12-09; Claude does not edit your Cursor settings)

Why files seemed missing: ~/.config/Cursor/User/settings.json has "**/servers/**": true in both search.exclude and
files.watcherExclude. The project is /home/thurtea/servers/am, so Cursor neither searched it nor noticed new or changed
files (they appeared only after a manual refresh). The fix: drop that one pattern from your user settings and keep the
project-specific exclusions in the project's own workspace file, where they apply to this project only.

## 1. ~/.config/Cursor/User/settings.json (you edit it; the only change is removing "**/servers/**" twice)

```json
{
    "search.followSymlinks": false,
    "search.exclude": {
        "**/Unity/**": true,
        "**/Downloads/**": true,
        "**/.local/**": true,
        "**/.cache/**": true,
        "**/node_modules/**": true,
        "**/Library/**": true
    },
    "files.watcherExclude": {
        "**/.git/objects/**": true,
        "**/.git/subtree-cache/**": true,
        "**/node_modules/**": true,
        "**/Unity/**": true,
        "**/.local/**": true,
        "**/.cache/**": true,
        "**/Library/**": true
    }
}
```

## 2. /home/thurtea/servers/am/am.code-workspace (replace its contents; open the project with File > Open Workspace)

The four bulky folders are left out of search and file watching, and only those: worktrees, .fx, test-reports, backups.
Paths are relative to the project root, so other projects are not affected. They stay visible in the file tree.

```json
{
    "folders": [
        { "path": ".", "name": "am" }
    ],
    "settings": {
        "search.exclude": {
            "worktrees/**": true,
            ".fx/**": true,
            "test-reports/**": true,
            "backups/**": true
        },
        "files.watcherExclude": {
            "worktrees/**": true,
            ".fx/**": true,
            "test-reports/**": true,
            "backups/**": true
        }
    }
}
```

Effects to expect:
- Search finds the live lib (nightmare3_fluffos_v2/lib), docs, tools, scripts and AetherMUDStudio again.
- Search does not look inside worktrees/ (staged candidates and their test runs). To search one worktree, right-click
  it in the file tree and use Find in Folder; that works despite the exclusion.
- Because worktrees/ is not watched, a file Claude creates there appears after a refresh of the file tree (the
  circular arrow at the top of the explorer). Everything outside the four folders updates by itself.
- Keeping one folder ("."), not one per subfolder, avoids each file showing up twice.
