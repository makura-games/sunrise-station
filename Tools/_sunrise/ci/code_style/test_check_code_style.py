"""Проверяет, какие строки найденного кода относятся к замечанию, в check_code_style.py."""

import unittest

from check_code_style import count_checked_lines


class CheckCodeStyleTest(unittest.TestCase):
    def test_counts_checked_lines(self) -> None:
        for code, count in {
            "private void Foo()\n{\n    Bar();\n}": 1,
            "Timer.Spawn(delay,\n    () =>\n    {\n        Bar();\n    })": 2,
            "_popup.PopupEntity(\n    message,\n    uid)": 3,
            "new StyleBoxFlat\n{\n    BackgroundColor = Color.FromHex(\"#ffffff\"),\n}": 4,
        }.items():
            with self.subTest(code):
                self.assertEqual(count, count_checked_lines(code))


if __name__ == "__main__":
    unittest.main()
