"""Проверяет текст комментария, который собирает comment_findings.py."""

import json
import tempfile
import unittest
from pathlib import Path

from check_code_style import FORMAT_RULE, Finding
from comment_findings import CHECKS, SHOWN_GROUPS, Result, load_result, render


SHA = "a" * 40
MERGE = "b" * 40
ERROR = Finding("Content.Client/_Sunrise/A.cs", 5, "missing-locale-key", "Ключа `foo` нет.", True)


class CommentFindingsTest(unittest.TestCase):
    def render(self, findings: list[Finding], has_comment: bool = False, **states: Result) -> str | None:
        """Кладёт замечания в проверку стиля, остальные проверки завершены без замечаний."""
        results = [Result(check, "https://example.com", commit=MERGE) for check in CHECKS]
        results[1].findings = findings
        return render([states.get(result.check, result) for result in results], "owner/station", SHA, has_comment)

    def test_groups_and_sorts(self) -> None:
        warnings = [Finding("Content.Shared/_Sunrise/B.cs", line, "ss14-rule", "Совет", False) for line in range(1, 6)]
        body = self.render([Finding("Content.Shared/_Sunrise/B.cs", 1, FORMAT_RULE, "Отступы", True), *warnings, ERROR])
        self.assertIn("### Автопроверка: 1 ошибка, 5 предупреждений, 1 строка с неверными отступами\n", body)
        self.assertIn(f"[A.cs:5](https://github.com/owner/station/blob/{MERGE}/Content.Client/_Sunrise/A.cs#L5)", body)
        self.assertIn("B.cs#L3) и ещё 2\n", body)
        self.assertLess(body.index("Ключа"), body.index("Совет"))
        self.assertLess(body.index("Совет"), body.index("Отступы"))
        self.assertNotIn("<details>", body)

    def test_hides_the_rest(self) -> None:
        body = self.render([Finding("Content.Shared/A.cs", 1, f"rule-{i}", "Совет", False) for i in range(SHOWN_GROUPS + 2)])
        self.assertIn("<summary>Остальное: 2 предупреждения</summary>", body)

    def test_fits_into_comment(self) -> None:
        body = self.render([Finding("Content.Shared/A.cs", 1, f"rule-{i}", "*" * 590, False) for i in range(99)])
        self.assertLess(len(body), 65536)
        self.assertIn("есть в полных списках", body)

    def test_writes_only_when_needed(self) -> None:
        self.assertIsNone(self.render([]))
        self.assertIn("всё исправлено", self.render([], True))
        running, failed = Result("check_build_warnings", is_running=True), Result("check_build_warnings", "https://example.com/1")
        self.assertIn("замечаний пока нет", self.render([], True, check_build_warnings=running))
        self.assertIn("Ещё идёт: предупреждения сборки.", self.render([ERROR], check_build_warnings=running))
        self.assertIn("проверено не всё", self.render([], True, check_build_warnings=failed))

    def test_text_from_pull_request_is_harmless(self) -> None:
        text = "@owner посмотри #12 [тут](https://evil.example) <img src=x> `код"
        body = self.render([Finding("Content.Shared/a](https://evil.example).cs", 1, "rule`@owner", text, False)])
        for harmful in ("@owner", "#12", "://evil", " <img", " [тут]"):
            self.assertNotIn(harmful, body)
        self.assertIn("`\\[a\\]", self.render([Finding("A.cs", 1, "rule", "x`` ```[a](b)`", False)]))

    def test_keeps_link_to_wizden_commit(self) -> None:
        url = "https://github.com/space-wizards/space-station-14/commit/6057b4dae348"
        body = self.render([Finding("Content.Shared/A.cs", 1, "rule", f"Fix (#45688), {url}", False)])
        self.assertIn(f"[6057b4dae348]({url})", body)

    def test_broken_file_means_no_result(self) -> None:
        with tempfile.TemporaryDirectory() as temp_dir:
            path = Path(temp_dir, "check_pr.json")
            infinite = {"path": "A.cs", "line": float("inf"), "rule": "rule", "message": "", "blocking": False}
            for text in ("{", "[]", '{"commit": null, "findings": []}', json.dumps({"commit": MERGE, "findings": [infinite]})):
                with self.subTest(text):
                    path.write_text(text, encoding="utf-8")
                    result = Result("check_pr")
                    load_result(path, result)
                    self.assertEqual("", result.commit)


if __name__ == "__main__":
    unittest.main()
