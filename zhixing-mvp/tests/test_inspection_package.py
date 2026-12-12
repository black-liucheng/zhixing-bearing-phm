from hashlib import sha256
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from tools import launch_inspection


class InspectionPackageTest(unittest.TestCase):
    def test_check_requires_intact_local_model_and_data(self):
        with TemporaryDirectory() as folder, patch.object(launch_inspection, "APP", Path(folder)):
            root = Path(folder)
            sample = root / "wave.csv"
            sample.write_bytes(b"0.001")
            (root / "manifest.json").write_text(json.dumps({"wave.csv": sha256(sample.read_bytes()).hexdigest()}))
            launch_inspection.check_files()
            sample.write_bytes(b"0.002")
            with self.assertRaisesRegex(RuntimeError, "已变更"):
                launch_inspection.check_files()
            sample.unlink()
            with self.assertRaisesRegex(RuntimeError, "缺失"):
                launch_inspection.check_files()

    def test_manifest_rejects_file_outside_service_dir(self):
        with TemporaryDirectory() as folder:
            root = Path(folder)
            app = root / "Service"
            app.mkdir()
            (root / "outside").write_bytes(b"outside")
            (app / "manifest.json").write_text(json.dumps({"../outside": sha256(b"outside").hexdigest()}))
            with patch.object(launch_inspection, "APP", app), self.assertRaises(RuntimeError):
                launch_inspection.check_files()
