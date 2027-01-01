"""Проверяет check_pr.py на временном репозитории с ветками форка, Wizden и движка."""

import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


SCRIPT_DIR = Path(__file__).resolve().parent
SYSTEM = "Content.Shared/Foo/FooSystem.cs"
REMOVED = "Content.Shared/Foo/OldSystem.cs"
WINDOW = "Content.Client/Foo/FooWindow.xaml"
LINES = [f"    var value{i} = Compute({i});" for i in range(30)]


def replace(lines: list[str], index: int, *new: str) -> str:
    return "\n".join([*lines[:index], *new, *lines[index + 1:]]) + "\n"


class CheckPrTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.temp = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        root = Path(cls.temp.name)
        cls.repo, cls.engine = root / "content", root / "engine"
        for repo in (cls.repo, cls.engine):
            repo.mkdir()
            cls.git("init", "-q", "-b", "master", repo=repo)

        cls.engines = {}
        for name in ("old", "current", "new"):
            cls.engines[name] = cls.commit({"version.txt": name}, name, cls.engine)
        cls.git("checkout", "-q", "-b", "side", cls.engines["old"], repo=cls.engine)
        cls.engines["side"] = cls.commit({"version.txt": "side"}, "side", cls.engine)
        cls.engines["missing"] = "1" * 40

        base = {SYSTEM: "\n".join(LINES) + "\n", REMOVED: "\n".join(LINES) + "\n", WINDOW: '<Control\n    Name="A">\n</Control>\n'}
        cls.commit(base, "Общий предок")
        cls.git("branch", "wizden")

        # Абсолютный путь со схемой file:// ведёт себя как настоящий удалённый репозиторий.
        cls.commit({".gitmodules": f'[submodule "RobustToolbox"]\n\tpath = RobustToolbox\n\turl = {cls.engine.as_uri()}\n'}, "Форк")
        cls.set_engine("old")
        cls.git("branch", "stale")
        cls.set_engine("current")

        cls.git("checkout", "-q", "wizden")
        cls.commit({SYSTEM: replace(LINES, 10, "    var value10 = ComputeSafely(10);")}, "Fix value (#1)")
        cls.git("rm", "-q", REMOVED)
        cls.git("commit", "-q", "-m", "Remove old system (#2)")

        for name in ("check_pr.py", "check_code_style.py"):
            target = cls.repo / "Tools/_sunrise/ci/code_style" / name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(SCRIPT_DIR / name, target)

    @classmethod
    def tearDownClass(cls) -> None:
        cls.temp.cleanup()

    @classmethod
    def git(cls, *args: str, repo: Path | None = None) -> str:
        identity = ("-c", "user.name=test", "-c", "user.email=test@example.com", "-c", "core.autocrlf=false")
        result = subprocess.run(["git", *identity, *args], cwd=repo or cls.repo, capture_output=True, text=True, encoding="utf-8")
        if result.returncode != 0:
            raise RuntimeError(result.stderr)
        return result.stdout.strip()

    @classmethod
    def commit(cls, files: dict[str, str], message: str, repo: Path | None = None) -> str:
        for name, text in files.items():
            path = (repo or cls.repo) / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8", newline="\n")
            cls.git("add", name, repo=repo)
        cls.git("commit", "-q", "-m", message, repo=repo)
        return cls.git("rev-parse", "HEAD", repo=repo)

    @classmethod
    def set_engine(cls, name: str) -> None:
        cls.git("update-index", "--add", "--cacheinfo", f"160000,{cls.engines[name]},RobustToolbox")
        cls.git("commit", "-q", "-m", f"Движок {name}")

    def check(
        self, files: dict[str, str] | None = None, engine: str | None = None, base: str = "master", target: str = "master",
    ) -> tuple[list[str], int]:
        """Создаёт PR от base в target и возвращает сработавшие правила и код завершения в строгом режиме."""
        self.git("checkout", "-q", "-B", "pr", base)
        if files:
            self.commit(files, "PR")
        if engine:
            self.set_engine(engine)
        env = {key: value for key, value in os.environ.items() if not key.startswith("GITHUB_")}
        result = subprocess.run(
            [sys.executable, "Tools/_sunrise/ci/code_style/check_pr.py", "--base", target, "--head", "pr", "--wizden", "wizden", "--strict"],
            cwd=self.repo, capture_output=True, text=True, encoding="utf-8", env=env,
        )
        self.assertEqual("", result.stderr)
        rules = re.findall(r"^\S+:\d+: ([\w-]+): ", result.stdout, re.MULTILINE)
        return rules, result.returncode

    def test_reports_place_already_changed_in_wizden(self) -> None:
        text = replace(LINES, 10, "    var value10 = ComputeFork(10); // Sunrise edit")
        self.assertEqual((["already-changed-in-wizden"], 0), self.check({SYSTEM: text}))

    def test_ignores_other_place_in_same_file(self) -> None:
        text = replace(LINES, 25, "    var value25 = ComputeFork(25); // Sunrise edit")
        self.assertEqual(([], 0), self.check({SYSTEM: text}))

    def test_ignores_port_of_wizden_change(self) -> None:
        self.assertEqual(([], 0), self.check({SYSTEM: self.git("show", f"wizden:{SYSTEM}") + "\n"}))

    def test_survives_file_deleted_in_wizden(self) -> None:
        self.assertEqual(([], 0), self.check({REMOVED: replace(LINES, 10, "    var value10 = ComputeFork(10);")}))

    def test_reports_vanilla_edit_without_marker(self) -> None:
        for name, lines in {
            "замена": ["    var value25 = ComputeFork(25);"], "удаление": [], "замена на другую строку Wizden": [LINES[5]],
        }.items():
            with self.subTest(name):
                self.assertEqual((["vanilla-edit-without-marker"], 0), self.check({SYSTEM: replace(LINES, 25, *lines)}))

    def test_accepts_marked_or_moved_deletion(self) -> None:
        for name, text in {
            "с маркером": replace(LINES, 25, "    // Sunrise edit - причина"),
            "перенос строки": replace(LINES, 25) + LINES[25] + "\n",
            "удалено в Wizden": replace(LINES, 10),
        }.items():
            with self.subTest(name):
                self.assertNotIn("vanilla-edit-without-marker", self.check({SYSTEM: text})[0])

    def test_accepts_every_marker_form(self) -> None:
        added = "    var fork = ComputeFork(25);"
        for name, lines in {
            "в строке": [f"{added} // Sunrise edit"],
            "над строкой": ["    // Sunrise added: причина", added],
            "блок": ["    // Sunrise added start", added, "", added, "    // Sunrise added end"],
        }.items():
            with self.subTest(name):
                self.assertEqual(([], 0), self.check({SYSTEM: replace(LINES, 25, *lines)}))

    def test_accepts_edit_inside_existing_block(self) -> None:
        block = [
            "    // Sunrise added start", *(f"    var fork{i} = ComputeFork({i});" for i in range(5)),
            "    // Sunrise edit start", "    var nested = ComputeFork(5);", "    // Sunrise edit end",
            *(f"    var fork{i} = ComputeFork({i});" for i in range(6, 16)), "    // Sunrise added end",
        ]
        base = self.check({SYSTEM: replace(LINES, 20, *block)}) and self.git("rev-parse", "pr")
        # Маркеры далеко от правки, в диффе их не видно.
        block[14] = "    var changed = ComputeFork(5);"
        self.assertEqual(([], 0), self.check({SYSTEM: replace(LINES, 20, *block)}, base=base, target=base))

    def test_ignores_xaml_and_fork_files(self) -> None:
        files = {WINDOW: '<Control\n    Name="B">\n</Control>\n', "Content.Shared/_Sunrise/Foo/BarSystem.cs": "public sealed class BarSystem;\n"}
        self.assertEqual(([], 0), self.check(files))

    def test_engine_versions(self) -> None:
        for engine, code in {"old": 1, "side": 1, "missing": 1, "new": 0}.items():
            with self.subTest(engine):
                self.assertEqual((["engine-changed"], code), self.check(engine=engine))

    def test_ignores_engine_in_stale_branch(self) -> None:
        self.assertEqual(([], 0), self.check({"Content.Shared/_Sunrise/A.cs": "public sealed class A;\n"}, base="stale"))


if __name__ == "__main__":
    unittest.main()
