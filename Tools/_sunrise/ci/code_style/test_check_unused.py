"""Проверяет check_unused.py на временном репозитории."""

import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


SCRIPT_DIR = Path(__file__).resolve().parent
FOO = "Content.Shared/_Sunrise/Foo/FooSystem.cs"
VANILLA = "Content.Server/Bar/BarSystem.cs"
OLD = "    public void OldUnused()\n    {\n    }\n"


def system(body: str) -> str:
    return f"public sealed partial class FooSystem : EntitySystem\n{{\n{body}}}\n"


class CheckUnusedTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.temp = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        cls.repo = Path(cls.temp.name)
        cls.git("init", "-q", "-b", "master")
        for name in ("check_unused.py", "check_locale.py", "check_code_style.py"):
            target = cls.repo / "Tools/_sunrise/ci/code_style" / name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(SCRIPT_DIR / name, target)
        cls.commit({
            FOO: system(OLD),
            VANILLA: "public sealed class BarSystem\n{\n}\n",
            "Content.Client/State/IOnStateEntered.cs": "public interface IOnStateEntered\n{\n    void OnStateEntered();\n}\n",
        })

    @classmethod
    def tearDownClass(cls) -> None:
        cls.temp.cleanup()

    @classmethod
    def git(cls, *args: str) -> None:
        identity = ("-c", "user.name=test", "-c", "user.email=test@example.com", "-c", "core.autocrlf=false")
        subprocess.run(["git", *identity, *args], cwd=cls.repo, check=True, capture_output=True)

    @classmethod
    def commit(cls, files: dict[str, str]) -> None:
        for name, text in files.items():
            path = cls.repo / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8", newline="\n")
        cls.git("add", "-A")
        cls.git("commit", "-q", "-m", "test")

    def check(self, body: str, **files: str) -> list[tuple[str, list[str]]]:
        """Добавляет код в систему форка и возвращает сработавшие правила и имена из сообщений."""
        self.git("checkout", "-q", "-B", "pr", "master")
        self.commit({FOO: system(OLD + body), **({VANILLA: files["vanilla"]} if files else {})})
        env = {key: value for key, value in os.environ.items() if not key.startswith("GITHUB_")}
        result = subprocess.run(
            [sys.executable, "Tools/_sunrise/ci/code_style/check_unused.py", "--base", "master"],
            cwd=self.repo, capture_output=True, text=True, encoding="utf-8", env=env,
        )
        self.assertEqual("", result.stderr)
        found = re.findall(r"^\S+:\d+: ([\w-]+): (.*)$", result.stdout, re.MULTILINE)
        return [(rule, re.findall(r"`(\w+)`", message)) for rule, message in found]

    def test_reports_event_without_subscriber(self) -> None:
        for name, body in {
            "поднимается": "    private void F()\n    {\n        var ev = new FooEvent();\n        RaiseLocalEvent(ref ev);\n    }\n\n    [A]\n",
            "создаётся по типу переменной": "    [A]\n    private void F()\n    {\n        FooEvent ev = new(1);\n    }\n",
            "упомянуто в комментарии": '    /// <see cref="FooEvent"/>\n    private int _value;\n',
        }.items():
            with self.subTest(name):
                found = self.check(body + "    public record struct FooEvent(int Value);\n")
                self.assertIn(("unused-event", ["FooEvent"]), found)

    def test_accepts_event_with_subscriber(self) -> None:
        for name, subscriber in {
            "атрибут": "    [SubscribeLocalEvent]\n    private void OnFoo(Entity<FooComponent> ent, ref FooEvent args)\n    {\n    }\n",
            "вызов": "        SubscribeLocalEvent<FooComponent, FooEvent>(OnFoo);\n",
            "вызов в две строки": "        SubscribeLocalEvent<FooComponent,\n            FooEvent>(OnFoo);\n",
            "сообщение окна": "            subs.Event<FooEvent>(OnFoo);\n",
        }.items():
            with self.subTest(name):
                self.assertEqual([], self.check("    public record struct FooEvent(int Value);\n" + subscriber))

    def test_checks_data_fields(self) -> None:
        for name, field in {
            "в строке": "    [DataField] public float Delay = 1f;\n",
            "атрибут выше": "    [DataField(required: true)]\n    [AutoNetworkedField]\n    public Dictionary<string, int> Delay = new();\n",
            "свойство": "    [DataField]\n    public TimeSpan Delay { get; private set; } = TimeSpan.FromSeconds(3);\n",
        }.items():
            with self.subTest(name):
                self.assertEqual([("unused-data-field", ["Delay"])], self.check(field))
                self.assertEqual([], self.check(field, vanilla="var delay = comp.Delay;\n"))
                self.assertEqual([("unused-data-field", ["Delay"])], self.check(field, vanilla="/*\nvar delay = comp.Delay;\n*/\n"))

    def test_checks_methods(self) -> None:
        method = "    public bool TryFoo(Entity<FooComponent?> ent)\n    {\n        return true;\n    }\n"
        self.assertEqual([("unused-method", ["TryFoo"])], self.check(method))
        self.assertEqual([("unused-method", ["TryFoo"])], self.check(method + method.replace("ent)", "ent, int value)")))
        self.assertEqual([], self.check(method, vanilla="if (_foo.TryFoo(ent)) // Sunrise edit\n"))

    def test_ignores_methods_called_by_engine(self) -> None:
        for name, body in {
            "атрибут": "    [Test]\n    public void Foo()\n    {\n    }\n",
            "атрибут с комментарием": "    [Test] // Проверка.\n    // Ещё одна.\n    public void Foo()\n    {\n    }\n",
            "закомментирован": "    /*\n    public void Foo()\n    {\n    }\n    */\n",
            "override": "    public override void Foo()\n    {\n    }\n",
            "интерфейс": "    public void OnStateEntered()\n    {\n    }\n",
            "конструктор": "    public FooSystem(int value)\n    {\n    }\n",
            "запись": "    public readonly record struct Foo(int Value);\n",
        }.items():
            with self.subTest(name):
                self.assertEqual([], self.check(body))


if __name__ == "__main__":
    unittest.main()
