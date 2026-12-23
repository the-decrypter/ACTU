import hashlib
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import train_student


class StudentFilesTest(unittest.TestCase):
    def test_prepares_and_reuses_a_regular_local_checkpoint(self):
        with TemporaryDirectory() as directory:
            cache = Path(directory)
            contents = {"config.json": b"config", "model.safetensors": b"weights"}
            siblings = [
                SimpleNamespace(rfilename=name, size=len(data), lfs=None)
                for name, data in contents.items()
            ]
            info = SimpleNamespace(sha="a" * 40, siblings=siblings)

            def download(repo_id, *, revision, local_dir, allow_patterns, cache_dir, force_download):
                self.assertEqual(repo_id, "owner/student")
                self.assertEqual(revision, info.sha)
                self.assertFalse(force_download)
                self.assertEqual(local_dir.parent, cache / "students" / "owner--student")
                self.assertEqual(cache_dir, cache / "hub-downloads")
                for name in allow_patterns:
                    (local_dir / name).write_bytes(contents[name])

            with (
                patch.object(train_student, "trainer_cache_dir", return_value=cache),
                patch("huggingface_hub.HfApi") as hub,
                patch("huggingface_hub.snapshot_download", side_effect=download) as snapshot,
                patch.object(train_student, "validate_weights"),
                patch.object(train_student, "load_metadata_files"),
            ):
                hub.return_value.model_info.return_value = info
                folder = train_student.prepare_student_model("owner/student")
                self.assertEqual(train_student.prepare_student_model("owner/student"), folder)
                self.assertTrue(train_student.has_regular_file(folder / "model.safetensors", 7))
                self.assertEqual(snapshot.call_count, 1)
                hub.return_value.model_info.assert_called_once_with("owner/student", files_metadata=True)

    def test_reuses_a_legacy_blob_only_when_its_content_matches(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            cache = root / "cache"
            data = b"checkpoint"
            digest = hashlib.sha256(data).hexdigest()
            blob = cache / "models--owner--student" / "blobs" / digest
            blob.parent.mkdir(parents=True)
            item = SimpleNamespace(
                rfilename="model.safetensors", size=len(data), lfs=SimpleNamespace(sha256=digest)
            )
            dest = root / item.rfilename

            with patch("huggingface_hub.constants.HF_HUB_CACHE", cache):
                blob.write_bytes(b"x" * len(data))
                self.assertFalse(train_student.copy_cached_weights("owner/student", item, dest))
                self.assertFalse(dest.exists())
                blob.write_bytes(data)
                self.assertTrue(train_student.copy_cached_weights("owner/student", item, dest))
                self.assertEqual(dest.read_bytes(), data)


if __name__ == "__main__":
    unittest.main()
