"""Проверяет check_open_prs.py на временном репозитории и списке PR с локального сервера."""

import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from threading import Thread

from check_code_style import FORMAT_RULE, Finding
from check_open_prs import SHOWN_FINDINGS, PullRequest, render


SCRIPT_DIR = Path(__file__).resolve().parent
SYSTEM = "Content.Shared/Foo/FooSystem.cs"
WINDOW = "Content.Client/_Sunrise/Foo/FooWindow.xaml"
LINES = [f"    var value{i} = Compute({i});" for i in range(30)]


def replace(index: int, line: str) -> str:
    return "\n".join([*LINES[:index], line, *LINES[index + 1:]]) + "\n"


class CheckOpenPrsTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.temp = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        root = Path(cls.temp.name)
        cls.remote, cls.repo = root / "owner/station", root / "local"
        cls.remote.mkdir(parents=True)
        cls.git("init", "-q", "-b", "master", cwd=cls.remote)
        cls.git("update-index", "--add", "--cacheinfo", f"160000,{'1' * 40},RobustToolbox", cwd=cls.remote)
        base = {
            SYSTEM: "\n".join(LINES) + "\n",
            "Resources/Locale/ru-RU/foo.ftl": "foo-title = Окно\n",
            "Resources/Locale/en-US/foo.ftl": "foo-title = Window\n",
        }
        cls.commit(base, "master")
        cls.git("branch", "old", cwd=cls.remote)
        cls.commit({SYSTEM: replace(5, "    var value5 = ComputeFork(5); // Sunrise edit")}, "master")
        cls.git("clone", "-q", "-o", "upstream", cls.remote.as_uri(), str(cls.repo), cwd=root)

        # PR появились уже после клонирования.
        cls.pulls = [
            cls.create_pull(1, "Чистый", {"Content.Shared/_Sunrise/readme.txt": "Текст\n"}),
            cls.create_pull(2, "Без | маркера", {SYSTEM: replace(20, "    var value20 = ComputeFork(20);")}, "old"),
            cls.create_pull(3, "Конфликт", {SYSTEM: replace(5, "    var value5 = ComputeOther(5); // Sunrise edit")}, "old"),
            cls.create_pull(4, "Нет ключа", {WINDOW: "<Label Text=\"{Loc 'foo-missing'}\" />\n"}),
            cls.create_pull(5, "Черновик", {WINDOW: "<Label Text=\"{Loc 'foo-title'}\" />\n"}, draft=True),
        ]

        engine_locale = cls.repo / "RobustToolbox/Resources/Locale/en-US/engine.ftl"
        engine_locale.parent.mkdir(parents=True)
        engine_locale.write_text("engine-key = Key\n", encoding="utf-8")
        for script in SCRIPT_DIR.glob("check_*.py"):
            target = cls.repo / "Tools/_sunrise/ci/code_style" / script.name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(script, target)
        # Так BuildChecker запускает скрипт из рабочей копии.
        hook = cls.repo / ".git/hooks/post-checkout"
        hook.parent.mkdir(exist_ok=True)
        hook.write_text(f'#!/bin/sh\ntouch "{(root / "hook-started").as_posix()}"\n', encoding="utf-8", newline="\n")
        hook.chmod(0o755)

        class Handler(BaseHTTPRequestHandler):
            def do_GET(self) -> None:
                found = self.path.startswith("/repos/owner/station/pulls?state=open&base=master&")
                self.send_response(200 if found else 404)
                self.end_headers()
                self.wfile.write(json.dumps(cls.pulls).encode())

            def log_message(self, *args) -> None:
                pass

        cls.server = HTTPServer(("127.0.0.1", 0), Handler)
        Thread(target=cls.server.serve_forever, daemon=True).start()

    @classmethod
    def tearDownClass(cls) -> None:
        cls.server.shutdown()
        cls.server.server_close()
        cls.temp.cleanup()

    @classmethod
    def git(cls, *args: str, cwd: Path) -> str:
        identity = ("-c", "user.name=test", "-c", "user.email=test@example.com", "-c", "core.autocrlf=false")
        result = subprocess.run(["git", *identity, *args], cwd=cwd, capture_output=True, text=True, encoding="utf-8")
        if result.returncode != 0:
            raise RuntimeError(result.stderr)
        return result.stdout.strip()

    @classmethod
    def commit(cls, files: dict[str, str], message: str) -> str:
        for name, text in files.items():
            path = cls.remote / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8", newline="\n")
            cls.git("add", name, cwd=cls.remote)
        cls.git("commit", "-q", "-m", message, cwd=cls.remote)
        return cls.git("rev-parse", "HEAD", cwd=cls.remote)

    @classmethod
    def create_pull(cls, number: int, title: str, files: dict[str, str], base: str = "master", draft: bool = False) -> dict:
        cls.git("checkout", "-q", "-b", f"pr-{number}", base, cwd=cls.remote)
        head = cls.commit(files, title)
        cls.git("checkout", "-q", "master", cwd=cls.remote)
        url = f"https://example.com/{number}"
        return {"number": number, "title": title, "user": {"login": "author"}, "html_url": url, "head": {"sha": head}, "draft": draft}

    def check(self, *args: str) -> tuple[dict[str, list[str]], str]:
        """Возвращает строки таблицы по номерам PR в порядке вывода и весь отчёт."""
        env = {key: value for key, value in os.environ.items() if not key.startswith("GITHUB_")}
        env |= {"GITHUB_API_URL": f"http://127.0.0.1:{self.server.server_port}", "no_proxy": "*"}
        result = subprocess.run(
            [sys.executable, "Tools/_sunrise/ci/code_style/check_open_prs.py", "--wizden", "upstream/old", *args],
            cwd=self.repo, capture_output=True, text=True, encoding="utf-8", env=env,
        )
        self.assertEqual(0, result.returncode, result.stderr + result.stdout)
        rows = [line.strip("| ").split(" | ") for line in result.stdout.split("\n") if line.startswith("| [#")]
        return {row[0].split("]")[0].removeprefix("[#"): row[1:] for row in rows}, result.stdout

    def test_builds_table_and_cleans_up(self) -> None:
        config = (self.repo / ".git/config").read_bytes()
        rows, report = self.check()
        self.assertEqual(["4", "2", "1", "3", "5"], list(rows))
        self.assertEqual(["author", "готов", "1", "0", "0", "`missing-locale-key`"], rows["4"])
        self.assertEqual(["author", "готов", "0", "1", "0", "`vanilla-edit-without-marker`"], rows["2"])
        self.assertEqual("конфликт", rows["3"][1])
        self.assertEqual("черновик", rows["5"][1])
        self.assertIn("Без \\| маркера", report)
        self.assertIn(f"**Ошибка** `{WINDOW}:1` `missing-locale-key`", report)

        self.assertEqual(1, len(self.git("worktree", "list", cwd=self.repo).splitlines()))
        self.assertEqual(config, (self.repo / ".git/config").read_bytes())
        self.assertFalse((Path(self.temp.name) / "hook-started").exists(), "Сработал git-хук")

    def test_filters_pulls(self) -> None:
        self.assertEqual({"1", "2", "3", "4"}, set(self.check("--skip-drafts")[0]))
        self.assertEqual({"1"}, set(self.check("--pr", "1")[0]))

    def test_formatting_does_not_hide_other_findings(self) -> None:
        formatting = [Finding("A.cs", line, FORMAT_RULE, "Отступ", True) for line in range(SHOWN_FINDINGS + 1)]
        other = [Finding("B.cs", 1, "other-error", "Ошибка", True), Finding("B.cs", 2, "other-warning", "Совет", False)]
        pulls = [PullRequest(n, "PR", "author", "", "", False, findings=items) for n, items in ((1, formatting), (2, formatting + other))]
        report = render(pulls, SHOWN_FINDINGS)
        self.assertIn(f"| готов | 1 | 1 | {SHOWN_FINDINGS + 1} | `other-error`, `other-warning` |", report)
        self.assertLess(report.index("| [#2]"), report.index("| [#1]"))
        self.assertIn("- **Ошибка** `B.cs:1`", report)
        self.assertIn("- И ещё 3.", report)


if __name__ == "__main__":
    unittest.main()
