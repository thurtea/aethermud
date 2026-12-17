#!/usr/bin/env python3
"""Validate Studio's remote paths without starting a driver or modifying the game."""
import json
import os
import sys
from pathlib import Path


def validate():
    names = ("AM_ROOT", "STUDIO_LIB", "STUDIO_DRIVER", "STUDIO_CONFIG")
    values = {}
    for name in names:
        value = os.environ.get(name, "")
        if not value or not Path(value).is_absolute():
            return f"{name} must be an absolute path"
        values[name] = Path(value)
    root, lib, driver, config = (values[name] for name in names)
    if not (root / "tools/testsuite/run_suite.py").is_file():
        return "project directory does not contain tools/testsuite/run_suite.py"
    if not (lib / "secure/daemon/master.c").is_file() or not (lib / "domains").is_dir():
        return "library directory does not contain the expected master and domains"
    if not driver.is_file() or not os.access(driver, os.X_OK):
        return "driver is not an executable file"
    if not config.is_file() or not os.access(config, os.R_OK):
        return "driver configuration is not a readable file"
    try:
        text = config.read_text(encoding="utf-8")
    except (OSError, UnicodeError) as error:
        return f"cannot read driver configuration: {error}"
    keys = {line.partition(":")[0].strip() for line in text.splitlines()
            if line.strip() and not line.lstrip().startswith("#") and ":" in line}
    if "mudlib directory" not in keys or not ({"external_port_1", "port number"} & keys):
        return "driver configuration is missing mudlib directory or a supported port setting"
    return None


if __name__ == "__main__":
    if sys.argv[1:] != ["validate"]:
        print(json.dumps({"ok": False, "error": "usage: paths.py validate"}))
        sys.exit(2)
    error = validate()
    print(json.dumps({"ok": error is None, "error": error}))
    sys.exit(2 if error else 0)
