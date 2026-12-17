import contextlib
import importlib.util
import io
import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch


spec = importlib.util.spec_from_file_location("studio_runner", Path(__file__).with_name("run_suite.py"))
runner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(runner)


class RunnerRefusalTests(unittest.TestCase):
    def test_missing_script(self):
        reason = runner.suite_refusal({"candidate": "missing-fixture", "script": "missing.py"})
        self.assertIn("script missing", reason)

    def test_legacy_script(self):
        with tempfile.TemporaryDirectory() as directory:
            script = Path(directory) / "legacy.py"
            script.touch()
            reason = runner.suite_refusal({"script_path": str(script), "candidate": "."})
        self.assertIn("does not support", reason)

    def test_isolation_failure_refuses_before_creating_a_run(self):
        with tempfile.TemporaryDirectory() as directory:
            script = Path(directory) / "fixture.py"
            script.touch()
            suite = {"script_path": str(script), "candidate": ".", "configurable_paths": True}
            output = io.StringIO()
            with patch.dict(runner.SUITES, {"fixture-test": suite}), \
                    patch.object(runner, "isolation_ok", return_value=(False, "namespace unavailable")), \
                    contextlib.redirect_stdout(output), self.assertRaises(SystemExit) as raised:
                runner.cmd_start("fixture-test")
            self.assertEqual(raised.exception.code, 3)
            self.assertIn("REFUSED: network isolation unavailable", json.loads(output.getvalue())["error"])
            self.assertEqual(list(Path(directory).iterdir()), [script])


if __name__ == "__main__":
    unittest.main()
