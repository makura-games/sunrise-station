"""Проверяет строки, изменённые относительно базовой ревизии: форматирование C#, правила ast-grep, размер окон."""

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from dataclasses import asdict, dataclass
from difflib import SequenceMatcher
from pathlib import Path


# check_open_prs.py проверяет чужие PR в отдельных копиях, а сами скрипты и правила берёт отсюда.
REPO_ROOT = Path(os.environ.get("CHECKED_ROOT") or Path(__file__).resolve().parents[4])
AST_GREP_CONFIG = Path(__file__).with_name("sgconfig.yml")
# Ванильный код не проверяем: его стиль задаёт апстрим, а правки в нём должны быть минимальными.
FORK_DIRS = ("_Sunrise", "_Scp", "_Fish", "_Lust")
FORK_PATHSPECS = [
    spec
    for fork in FORK_DIRS
    for spec in (
        f":(glob)Content.*/**/{fork}/**/*.cs",
        f":(glob)Content.*/**/{fork}/**/*.xaml",
        f":(glob)Resources/Prototypes/**/{fork}/**/*.yml",
    )
]
FORMAT_RULE = "dotnet-format"
FORMAT_MESSAGE = "Отступы, пробелы или пустые строки не соответствуют .editorconfig. Отформатируйте строку в IDE."
UI_CLASS_LINES = 400
# Мелкую правку в уже большом классе не трогаем: разделять его в чужом PR не просят.
UI_CHANGED_LINES = 50
# Ограничение длины командной строки в Windows.
FILES_PER_RUN = 200
# Нарушение здесь весь найденный код, а не только строки до первой скобки.
BODY_RULES = {"ss14-ui-dispose", "ss14-if-too-many-conditions", "ss14-loop-multiline-needs-braces"}
# Такие строки идут пачкой, хватит одного замечания на файл.
ONCE_PER_FILE_RULES = {
    "ss14-subscribe-with-attribute", "ss14-server-verb-needs-reason", "ss14-test-checks-data", "ss14-no-internal",
}
SUMMARY_LIMIT = 200
HUNK = re.compile(r"^@@ -\d+(?:,(\d+))? \+(\d+)(?:,(\d+))? @@")


@dataclass(frozen=True, order=True)
class Finding:
    path: str
    line: int
    rule: str
    message: str
    blocking: bool


def run(command: list[str], ok_codes: tuple[int, ...] = (0,), cwd: Path = REPO_ROOT) -> str:
    result = subprocess.run(command, cwd=cwd, capture_output=True, text=True, encoding="utf-8", errors="replace")
    if result.returncode not in ok_codes:
        raise RuntimeError(f"{command[0]} завершился с кодом {result.returncode}:\n{result.stdout}\n{result.stderr}")
    return result.stdout


def parse_changed_lines(diff: str) -> dict[str, set[int]]:
    changed: dict[str, set[int]] = {}
    path = ""
    body_lines = 0

    for line in diff.split("\n"):
        # Содержимое ханка пропускаем по счётчику: добавленная строка сама может начинаться с "++ b/".
        if body_lines > 0:
            if not line.startswith("\\"):
                body_lines -= 1
            continue
        if line.startswith("+++ b/"):
            path = line.removeprefix("+++ b/").rstrip("\t\r")
        elif match := HUNK.match(line):
            removed, start, added = (int(group) if group is not None else 1 for group in match.groups())
            body_lines = removed + added
            changed.setdefault(path, set()).update(range(start, start + added))

    return {path: lines for path, lines in changed.items() if lines}


def get_changed_lines(base: str, pathspecs: list[str]) -> dict[str, set[int]]:
    merge_base = run(["git", "merge-base", base, "HEAD"]).strip()
    return parse_changed_lines(run([
        "git", "-c", "core.quotePath=false", "diff", "--unified=0", "--no-color", "--no-ext-diff",
        "--find-renames", "--diff-filter=ACMR", "--src-prefix=a/", "--dst-prefix=b/", merge_base, "--", *pathspecs,
    ]))


def count_checked_lines(rule: str, code: str) -> int:
    # У класса или метода смотрим только заголовок, иначе правка в теле поднимет старое замечание.
    # Скобки после `new` это инициализатор, он относится к замечанию целиком.
    is_whole = rule in BODY_RULES or code.startswith("new ")
    return (code if is_whole else code.split("{", 1)[0].rstrip()).count("\n") + 1


def check_ast_grep(changed: dict[str, set[int]]) -> set[Finding]:
    findings, reported = set(), set()
    paths = sorted(path for path in changed if path.endswith((".cs", ".yml")))
    for i in range(0, len(paths), FILES_PER_RUN):
        # Код 1 означает, что найдены нарушения уровня error.
        output = run([
            "ast-grep", "scan", "--config", str(AST_GREP_CONFIG), "--json=stream", *paths[i:i + FILES_PER_RUN],
        ], (0, 1))
        for match in map(json.loads, filter(None, output.split("\n"))):
            path, rule = match["file"].replace("\\", "/"), match["ruleId"]
            start = match["range"]["start"]["line"] + 1
            touched = changed[path].intersection(range(start, start + count_checked_lines(rule, match["text"])))
            if touched and not (rule in ONCE_PER_FILE_RULES and (path, rule) in reported):
                reported.add((path, rule))
                findings.add(Finding(path, min(touched), rule, match["message"], match["severity"] == "error"))
    return findings


def read_lines(path: Path) -> list[str]:
    # BOM и вид перевода строк не сравниваем: они зависят от системы и настроек git.
    return path.read_bytes().decode("utf-8-sig", errors="replace").replace("\r\n", "\n").split("\n")


def find_reformatted_lines(original: list[str], formatted: list[str]) -> set[int]:
    lines = set()
    for tag, start, end, _, _ in SequenceMatcher(None, original, formatted, autojunk=False).get_opcodes():
        if tag == "insert":
            # Не хватает строки между соседними: замечание относится к любой из них.
            lines.update((start, start + 1))
        elif tag != "equal":
            lines.update(range(start + 1, end + 1))
    return lines


def check_format(changed: dict[str, set[int]]) -> set[Finding]:
    files = sorted(path for path in changed if path.endswith(".cs"))
    if not files:
        return set()

    findings = set()
    # Форматируем копию: отчёт самого dotnet format относит отступ к предыдущей строке.
    with tempfile.TemporaryDirectory() as temp_dir:
        copy_root = Path(temp_dir)
        shutil.copy(REPO_ROOT / ".editorconfig", copy_root)
        for path in files:
            target = copy_root / path
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(REPO_ROOT / path, target)

        run(["dotnet", "format", "whitespace", ".", "--folder"], cwd=copy_root)

        for path in files:
            reformatted = find_reformatted_lines(read_lines(REPO_ROOT / path), read_lines(copy_root / path))
            for line in reformatted & changed[path]:
                findings.add(Finding(path, line, FORMAT_RULE, FORMAT_MESSAGE, True))
    return findings


def check_ui_size(changed: dict[str, set[int]]) -> set[Finding]:
    findings = set()
    for path, lines in changed.items():
        if not path.endswith(".xaml.cs") or len(lines) < UI_CHANGED_LINES:
            continue
        total = len(read_lines(REPO_ROOT / path))
        if total > UI_CLASS_LINES:
            message = (
                f"В классе {total} строк. Вынесите самостоятельные элементы в отдельные контролы, "
                "остальное разделите на partial-файлы по смыслу."
            )
            findings.add(Finding(path, min(lines), "large-ui-class", message, False))
    return findings


def escape(value: str, is_property: bool = False) -> str:
    value = value.replace("%", "%25").replace("\r", "%0D").replace("\n", "%0A")
    return value.replace(":", "%3A").replace(",", "%2C") if is_property else value


def report(title: str, findings: list[Finding], files: int, strict: bool) -> None:
    for item in findings:
        if os.environ.get("GITHUB_ACTIONS") == "true":
            level = "error" if strict and item.blocking else "warning"
            location = f"file={escape(item.path, True)},line={item.line}"
            print(f"::{level} {location},title={item.rule}::{escape(item.message)}")
        else:
            print(f"{item.path}:{item.line}: {item.rule}: {item.message}")

    total = f"Проверено файлов: {files}, замечаний в изменённых строках: {len(findings)}"
    print(total)

    # Отсюда замечания берёт comment_findings.py.
    if folder := os.environ.get("FINDINGS_DIR"):
        os.makedirs(folder, exist_ok=True)
        data = {"commit": os.environ.get("GITHUB_SHA"), "findings": [asdict(item) for item in findings]}
        Path(folder, f"{Path(sys.argv[0]).stem}.json").write_text(json.dumps(data), encoding="utf-8")

    # GitHub показывает только первые аннотации шага, поэтому полный список кладём в сводку.
    if summary := os.environ.get("GITHUB_STEP_SUMMARY"):
        lines = [f"## {title}", "", total, ""]
        if findings:
            lines += ["| Строка | Правило | Описание |", "| --- | --- | --- |"]
            for item in findings[:SUMMARY_LIMIT]:
                message = item.message.replace("|", "\\|").replace("\n", " ")
                lines.append(f"| `{item.path}:{item.line}` | `{item.rule}` | {message} |")
        if len(findings) > SUMMARY_LIMIT:
            lines += ["", f"Показаны первые {SUMMARY_LIMIT}."]
        with open(summary, "a", encoding="utf-8") as file:
            file.write("\n".join(lines) + "\n")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base", required=True, help="ревизия, с которой сравнивается рабочая копия")
    parser.add_argument("--strict", action="store_true", help="завершиться с ошибкой, если есть блокирующие замечания")
    args = parser.parse_args()

    changed = get_changed_lines(args.base, FORK_PATHSPECS)
    findings = sorted(check_ast_grep(changed) | check_format(changed) | check_ui_size(changed))
    report("Стиль кода", findings, len(changed), args.strict)
    return int(args.strict and any(item.blocking for item in findings))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
