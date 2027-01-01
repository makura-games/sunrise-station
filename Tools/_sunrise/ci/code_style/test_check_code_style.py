"""Проверяет, какие строки найденного кода относятся к замечанию, в check_code_style.py."""

import json
import unittest
from unittest.mock import patch

from check_code_style import check_ast_grep, count_checked_lines


PATH = "Content.Client/_Sunrise/Foo.cs"


class CheckCodeStyleTest(unittest.TestCase):
    def check(self, changed: set[int], *matches: tuple[str, int, str]) -> list[tuple[int, str]]:
        """Подменяет вывод ast-grep находками (правило, строка, код) и возвращает замечания."""
        output = "\n".join(json.dumps({
            "file": PATH, "ruleId": rule, "text": text, "message": "", "severity": "warning", "range": {"start": {"line": line - 1}},
        }) for rule, line, text in matches)
        with patch("check_code_style.run", return_value=output):
            return sorted((item.line, item.rule) for item in check_ast_grep({PATH: changed}))

    def test_counts_checked_lines(self) -> None:
        for code, count in {
            "private void Foo()\n{\n    Bar();\n}": 1,
            "Timer.Spawn(delay,\n    () =>\n    {\n        Bar();\n    })": 2,
            "_popup.PopupEntity(\n    message,\n    uid)": 3,
            "new StyleBoxFlat\n{\n    BackgroundColor = Color.FromHex(\"#ffffff\"),\n}": 4,
        }.items():
            with self.subTest(code):
                self.assertEqual(count, count_checked_lines("ss14-rule", code))

    def test_reports_change_in_dispose_body(self) -> None:
        code = "protected override void Dispose(bool disposing)\n{\n    _window?.Dispose();\n}"
        self.assertEqual([(12, "ss14-ui-dispose")], self.check({12}, ("ss14-ui-dispose", 10, code)))

    def test_reports_change_after_braces_in_condition(self) -> None:
        code = "input.Stage is { } stage && stage < step.Min\n    || input.Stage == null"
        rule = "ss14-if-too-many-conditions"
        self.assertEqual([(11, rule)], self.check({11}, (rule, 10, code)))

    def test_reports_only_changed_subscriptions_once(self) -> None:
        rule = "ss14-subscribe-with-attribute"
        matches = [(rule, line, "SubscribeLocalEvent<AComponent, BEvent>(OnB)") for line in (10, 11, 12)]
        self.assertEqual([(11, rule)], self.check({11, 12}, *matches))


if __name__ == "__main__":
    unittest.main()
