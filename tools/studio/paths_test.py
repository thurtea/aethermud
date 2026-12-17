import os
import stat
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


SCRIPT = Path(__file__).with_name("paths.py")


class PathValidationTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        root = Path(self.tmp.name)
        for directory in ("project/tools/testsuite", "lib/secure/daemon", "lib/domains", "bin"):
            (root / directory).mkdir(parents=True)
        (root / "project/tools/testsuite/run_suite.py").touch()
        (root / "lib/secure/daemon/master.c").touch()
        driver = root / "bin/driver"
        driver.touch()
        driver.chmod(stat.S_IRUSR | stat.S_IWUSR | stat.S_IXUSR)
        config = root / "bin/config"
        config.write_text("mudlib directory : /lib\nexternal_port_1 : telnet 4000\n")
        self.env = dict(os.environ, AM_ROOT=str(root / "project"), STUDIO_LIB=str(root / "lib"),
                        STUDIO_DRIVER=str(driver), STUDIO_CONFIG=str(config))

    def run_validation(self):
        return subprocess.run([sys.executable, "-I", str(SCRIPT), "validate"], env=self.env,
                              capture_output=True, text=True)

    def test_valid_paths(self):
        result = self.run_validation()
        self.assertEqual(result.returncode, 0, result.stdout)

    def test_missing_library_is_refused(self):
        self.env["STUDIO_LIB"] += "-missing"
        result = self.run_validation()
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("library directory", result.stdout)

    def test_unusable_config_is_refused(self):
        Path(self.env["STUDIO_CONFIG"]).write_text("not a driver configuration\n")
        result = self.run_validation()
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("configuration", result.stdout)


if __name__ == "__main__":
    unittest.main()
