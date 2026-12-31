"""Проверяет в check_code_style.py, где лежат переводы, на временном репозитории."""

import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


SCRIPT_DIR = Path(__file__).resolve().parent
LOCALE = "Resources/Locale/ru-RU"
BASE = {
    "Resources/Prototypes/Entities/Boards.yml": "- type: entity\n  parent: Base\n  id: Board # плата\n\n- type: recipe\n  id: Recipe\n",
    "Resources/Prototypes/_Sunrise/Tools/saw.yml": "- type: recipe\n  id: Board\n\n- type: entity\n  id: Saw\n  components:\n  - type: Tag\n",
    "Resources/Prototypes/_Starlight/pen.yml": "-  type: entity\n   id: Pen\n",
    f"{LOCALE}/_prototypes/_sunrise/old.ftl": "ent-Board = плата\n    .desc = Плата.\n",
}


class LocalePathTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.temp = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        cls.repo = Path(cls.temp.name)
        cls.git("init", "-q", "-b", "master")
        target = cls.repo / "Tools/_sunrise/ci/code_style/check_code_style.py"
        target.parent.mkdir(parents=True)
        shutil.copy(SCRIPT_DIR / target.name, target)
        cls.commit(BASE)

    @classmethod
    def tearDownClass(cls) -> None:
        cls.temp.cleanup()

    @classmethod
    def git(cls, *args: str) -> None:
        identity = ("-c", "user.name=test", "-c", "user.email=test@example.com", "-c", "core.autocrlf=false")
        subprocess.run(["git", *identity, *args], cwd=cls.repo, check=True, capture_output=True)

    @classmethod
    def commit(cls, files: dict[str, str | None]) -> None:
        for name, text in files.items():
            path = cls.repo / name
            if text is None:
                path.unlink()
                continue
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8", newline="\n")
        cls.git("add", "-A")
        cls.git("commit", "-q", "-m", "test")

    def check(self, files: dict[str, str | None]) -> list[tuple[str, str]]:
        """Создаёт PR и возвращает сработавшие правила и пути, которые они советуют."""
        self.git("checkout", "-q", "-B", "pr", "master")
        self.commit({f"{LOCALE}/{name}": text for name, text in files.items()})
        env = {key: value for key, value in os.environ.items() if not key.startswith("GITHUB_")}
        result = subprocess.run(
            [sys.executable, "Tools/_sunrise/ci/code_style/check_code_style.py", "--base", "master"],
            cwd=self.repo, capture_output=True, text=True, encoding="utf-8", env=env,
        )
        self.assertEqual("", result.stderr)
        findings = re.findall(r"^\S+:\d+: ([\w-]+): (.*)$", result.stdout, re.MULTILINE)
        return [(rule, "".join(re.findall(rf"в `{LOCALE}/(.+)`", message))) for rule, message in findings]

    def test_accepts_path_of_prototype(self) -> None:
        self.assertEqual([], self.check({
            "_prototypes/entities/boards.ftl": "ent-Board = плата\n",
            "_prototypes/_sunrise/tools/saw.ftl": "ent-Saw = пила\n",
            "_strings/_sunrise/saw.ftl": "saw-popup = Вжух!\n",
        }))

    def test_accepts_other_fork_in_sunrise_folder(self) -> None:
        self.assertEqual([], self.check({"_prototypes/_sunrise/pen.ftl": "ent-Pen = ручка\n"}))

    def test_reports_vanilla_entity_in_fork_folder(self) -> None:
        expected = [("locale-path-mismatch", "_prototypes/entities/boards.ftl")]
        self.assertEqual(expected, self.check({"_prototypes/_sunrise/entities/boards.ftl": "ent-Board = плата\n"}))

    def test_reports_entity_in_strings(self) -> None:
        expected = [("locale-path-mismatch", "_prototypes/_sunrise/tools/saw.ftl")]
        self.assertEqual(expected, self.check({"_strings/_sunrise/saw.ftl": "ent-Saw = пила\n"}))

    def test_reports_string_in_prototypes(self) -> None:
        expected = [("locale-string-in-prototypes", "_strings/_sunrise/medical/surgery.ftl")]
        self.assertEqual(expected, self.check({"_prototypes/_sunrise/medical/surgery.ftl": "surgery-step-start = Начинает\n"}))

    def test_reports_unknown_entity(self) -> None:
        # Recipe это id рецепта, а не сущности.
        self.assertEqual([("locale-unknown-entity", "")], self.check({"_prototypes/a.ftl": "ent-Recipe = рецепт\nent-Typo = опечатка\n"}))

    def test_reports_moved_file(self) -> None:
        expected = [("locale-path-mismatch", "_prototypes/entities/boards.ftl")]
        self.assertEqual(expected, self.check({
            "_prototypes/_sunrise/old.ftl": None,
            "_prototypes/_sunrise/moved.ftl": BASE[f"{LOCALE}/_prototypes/_sunrise/old.ftl"],
        }))

    def test_ignores_edit_of_existing_translation(self) -> None:
        self.assertEqual([], self.check({"_prototypes/_sunrise/old.ftl": "ent-Board = печатная плата\n    .desc = Новая плата.\n"}))


if __name__ == "__main__":
    unittest.main()
