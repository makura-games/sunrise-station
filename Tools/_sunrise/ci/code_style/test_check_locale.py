"""Проверяет check_locale.py на временном репозитории с веткой Wizden."""

import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


SCRIPT_DIR = Path(__file__).resolve().parent
RU, EN = "Resources/Locale/ru-RU", "Resources/Locale/en-US"
FORK = "_strings/_sunrise/foo.ftl"
BASE = {
    "Resources/Prototypes/Entities/Boards.yml": "- type: entity\n  parent: Base\n  id: Board # плата\n\n- type: recipe\n  id: Recipe\n",
    "Resources/Prototypes/_Sunrise/Tools/saw.yml": "- type: recipe\n  id: Board\n\n- type: entity\n  id: Saw\n  components:\n  - type: Tag\n",
    "Resources/Prototypes/_Starlight/pen.yml": "-  type: entity\n   id: Pen\n",
    "Content.Shared/Foo.cs": 'Loc.GetString("foo-popup"); Loc.GetString("foo-verb"); Loc.GetString($"foo-kind-{kind}");\n',
    f"{RU}/_prototypes/_sunrise/old.ftl": "ent-Board = плата\n    .desc = Плата.\n",
    f"{RU}/{FORK}": "foo-verb = Включить\n",
}


class CheckLocaleTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.temp = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        cls.repo = Path(cls.temp.name)
        cls.git("init", "-q", "-b", "wizden")
        cls.commit({f"{EN}/foo/foo.ftl": "foo-popup = Click!\n"})
        cls.git("checkout", "-q", "-b", "master")
        for name in ("check_locale.py", "check_code_style.py"):
            target = cls.repo / "Tools/_sunrise/ci/code_style" / name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(SCRIPT_DIR / name, target)
        cls.commit(BASE)
        # Движок это подмодуль, в коммиты он не попадает.
        engine = cls.repo / "RobustToolbox" / EN / "engine.ftl"
        engine.parent.mkdir(parents=True)
        engine.write_text("engine-key = Engine\n", encoding="utf-8")
        (cls.repo / ".git/info/exclude").write_text("RobustToolbox\n", encoding="utf-8")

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
        self.commit(files)
        return self.run_script(self.repo)

    def run_script(self, repo: Path) -> list[tuple[str, str]]:
        env = {key: value for key, value in os.environ.items() if not key.startswith("GITHUB_")}
        result = subprocess.run(
            [sys.executable, "Tools/_sunrise/ci/code_style/check_locale.py", "--base", "master", "--wizden", "wizden"],
            cwd=repo, capture_output=True, text=True, encoding="utf-8", env=env,
        )
        self.assertEqual("", result.stderr)
        findings = re.findall(r"^\S+:\d+: ([\w-]+): (.*)$", result.stdout, re.MULTILINE)
        return [(rule, "".join(re.findall(r"в `(Resources/.+)`", message))) for rule, message in findings]

    def test_accepts_path_of_prototype(self) -> None:
        self.assertEqual([], self.check({
            f"{RU}/_prototypes/entities/boards.ftl": "ent-Board = плата\n",
            f"{RU}/_prototypes/_sunrise/tools/saw.ftl": "ent-Saw = пила\n",
        }))

    def test_accepts_other_fork_in_sunrise_folder(self) -> None:
        self.assertEqual([], self.check({f"{RU}/_prototypes/_sunrise/pen.ftl": "ent-Pen = ручка\n"}))

    def test_reports_vanilla_entity_in_fork_folder(self) -> None:
        expected = [("locale-path-mismatch", f"{RU}/_prototypes/entities/boards.ftl")]
        self.assertEqual(expected, self.check({f"{RU}/_prototypes/_sunrise/entities/boards.ftl": "ent-Board = плата\n"}))

    def test_reports_entity_in_strings(self) -> None:
        expected = [("locale-path-mismatch", f"{RU}/_prototypes/_sunrise/tools/saw.ftl")]
        self.assertEqual(expected, self.check({f"{RU}/_strings/_sunrise/saw.ftl": "ent-Saw = пила\n"}))

    def test_reports_string_in_prototypes(self) -> None:
        text = "foo-kind-saw = Пила\n"
        expected = [("locale-string-in-prototypes", f"{RU}/_strings/_sunrise/tools.ftl")]
        self.assertEqual(expected, self.check({f"{RU}/_prototypes/tools.ftl": text, f"{EN}/{FORK}": text}))

    def test_reports_unknown_entity(self) -> None:
        # Recipe это id рецепта, а не сущности.
        text = "ent-Recipe = рецепт\nent-Typo = опечатка\n"
        self.assertEqual([("locale-unknown-entity", "")], self.check({f"{RU}/_prototypes/a.ftl": text}))

    def test_reports_moved_file(self) -> None:
        expected = [("locale-path-mismatch", f"{RU}/_prototypes/entities/boards.ftl")]
        self.assertEqual(expected, self.check({
            f"{RU}/_prototypes/_sunrise/old.ftl": None,
            f"{RU}/_prototypes/_sunrise/moved.ftl": BASE[f"{RU}/_prototypes/_sunrise/old.ftl"],
        }))

    def test_ignores_edit_of_existing_translation(self) -> None:
        self.assertEqual([], self.check({
            f"{RU}/_prototypes/_sunrise/old.ftl": "ent-Board = печатная плата\n    .desc = Новая плата.\n",
            f"{RU}/{FORK}": "foo-verb = Активировать\n",
        }))

    def test_accepts_fork_string_in_both_languages(self) -> None:
        text = "foo-kind-saw = Пила\n"
        self.assertEqual([], self.check({f"{RU}/_sunrise/kinds.ftl": text, f"{EN}/_sunrise/kinds.ftl": text}))

    def test_accepts_string_of_wizden_in_vanilla_file(self) -> None:
        self.assertEqual([], self.check({f"{RU}/foo/foo.ftl": "foo-popup = Щёлк!\n"}))

    def test_reports_fork_string_in_vanilla_file(self) -> None:
        text = "foo-kind-saw = Пила\n"
        expected = [("locale-string-in-vanilla-file", f"{culture}/_strings/_sunrise/foo/foo.ftl") for culture in (EN, RU)]
        self.assertEqual(expected, self.check({f"{RU}/_strings/foo/foo.ftl": text, f"{EN}/foo/foo.ftl": "foo-popup = Click!\n" + text}))

    def test_reports_string_in_one_language(self) -> None:
        expected = [("locale-one-language", f"{EN}/_strings/_sunrise/new.ftl")]
        self.assertEqual(expected, self.check({f"{RU}/_strings/_sunrise/new.ftl": "foo-kind-saw = Пила\n"}))

    def test_ignores_moved_string(self) -> None:
        self.assertEqual([], self.check({f"{RU}/{FORK}": None, f"{RU}/_strings/_sunrise/new.ftl": BASE[f"{RU}/{FORK}"]}))

    def test_reports_unused_key_once(self) -> None:
        text = "foo-unused = Никто не увидит\ncmd-foo-desc = Команда\n"
        self.assertEqual([("locale-unused-key", "")], self.check({f"{RU}/_sunrise/a.ftl": text, f"{EN}/_sunrise/a.ftl": text}))

    def test_reports_entity_without_russian_name(self) -> None:
        # Абстрактный прототип, спавнер и сущность без своего имени в перевод не просятся.
        text = "".join(f"- type: entity\n  id: {name}\n{fields}\n" for name, fields in (
            ("Drill", "  name: drill\n"), ("BaseDrill", "  abstract: true\n  name: drill\n"),
            ("DrillSpawner", "  name: drill spawner\n"), ("DrillRed", "  parent: Drill\n"),
        ))
        expected = [("locale-untranslated-entity", f"{RU}/_prototypes/_sunrise/tools/drill.ftl")]
        self.assertEqual(expected, self.check({"Resources/Prototypes/_Sunrise/Tools/drill.yml": text}))

    def test_reports_marker_in_russian_file(self) -> None:
        text = "# Sunrise edit start - причина\nfoo-popup = Click\n# Sunrise edit end\n"
        self.assertEqual([("locale-fork-marker", "")], self.check({f"{RU}/foo/foo.ftl": text, f"{EN}/foo/foo.ftl": text}))

    def test_reports_missing_key(self) -> None:
        code = 'Loc.GetString("foo-verb"); Loc.GetString("foo-typo");\n'
        self.assertEqual([("missing-locale-key", "")], self.check({"Content.Shared/_Sunrise/Bar.cs": code}))

    def test_ignores_keys_in_comments(self) -> None:
        self.assertEqual([], self.check({
            "Content.Shared/_Sunrise/Bar.cs": 'Foo(); // Loc.GetString("foo-typo")\n/*\nLoc.GetString("foo-typo");\n*/\n',
            "Content.Client/_Sunrise/Bar.xaml": "<Control>\n<!--\n<Label Text=\"{Loc 'foo-typo'}\" />\n-->\n</Control>\n",
        }))

    def test_reads_code_after_url(self) -> None:
        code = 'Open("https://example.com"); Loc.GetString("foo-typo");\n'
        self.assertEqual([("missing-locale-key", "")], self.check({"Content.Shared/_Sunrise/Bar.cs": code}))

    def test_reads_code_after_raw_string(self) -> None:
        code = 'Foo("""\n" /* текст\n""");\nLoc.GetString("foo-typo");\n/* комментарий */\n'
        self.assertEqual([("missing-locale-key", "")], self.check({"Content.Shared/_Sunrise/Bar.cs": code}))

    def test_reads_engine_keys_from_main_copy(self) -> None:
        self.assertEqual([], self.check({"Content.Shared/_Sunrise/Bar.cs": 'Loc.GetString("engine-key");\n'}))
        with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as temp_dir:
            self.git("worktree", "add", "-q", "--detach", temp_dir, "pr")
            self.assertEqual([], self.run_script(Path(temp_dir)))


if __name__ == "__main__":
    unittest.main()
