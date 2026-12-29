import importlib.util
import pathlib
import tempfile
import unittest
from unittest.mock import patch

SPEC = importlib.util.spec_from_file_location(
    "bla_windows", pathlib.Path(__file__).resolve().parents[2] / "tools/bla-protect-windows.py"
)
bla = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(bla)


class StagingTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        root = pathlib.Path(self.temp.name)
        self.source = root / "original.exe"
        self.source.write_bytes(b"original")
        self.output = root / "stage" / "OpenSweep.exe"
        self.report = root / "stage" / "report.json"
        self.which = patch.object(bla.shutil, "which", return_value="npx")
        self.which.start()
        self.addCleanup(self.which.stop)

    def runner(self, npx, command, *args):
        if command == "protect":
            output = pathlib.Path(args[2])
            output.write_bytes(self.source.read_bytes() + b"overlay")
            return {
                "detectedFormat": "dotnet-managed",
                "originalSha256": bla.sha256(self.source.read_bytes()),
                "protectedSha256": bla.sha256(output.read_bytes()),
            }
        return {"overallPassed": True}

    def test_stages_verified_output_without_modifying_input(self):
        summary = bla.stage_protection(self.source, self.output, self.report, self.runner)
        self.assertEqual(self.source.read_bytes(), b"original")
        self.assertEqual(self.output.read_bytes(), b"originaloverlay")
        self.assertTrue(summary["structuralVerificationPassed"])
        self.assertTrue(self.report.is_file())

    def test_rejects_failed_verification(self):
        def fail(npx, command, *args):
            return self.runner(npx, command, *args) if command == "protect" else {"overallPassed": False}
        with self.assertRaises(RuntimeError):
            bla.stage_protection(self.source, self.output, self.report, fail)
        self.assertFalse(self.output.exists())
        self.assertFalse(self.report.exists())

    def test_rejects_digest_mismatch(self):
        def mismatch(npx, command, *args):
            result = self.runner(npx, command, *args)
            result["protectedSha256"] = "bad"
            return result
        with self.assertRaises(RuntimeError):
            bla.stage_protection(self.source, self.output, self.report, mismatch)
        self.assertFalse(self.output.exists())

    def test_refuses_to_overwrite(self):
        self.output.parent.mkdir()
        self.output.write_bytes(b"existing")
        with self.assertRaises(FileExistsError):
            bla.stage_protection(self.source, self.output, self.report, self.runner)
        self.assertEqual(self.output.read_bytes(), b"existing")


if __name__ == "__main__":
    unittest.main()
