"""Проверяет строки, изменённые относительно базовой ревизии: форматирование C#, правила ast-grep, локализацию."""

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from dataclasses import dataclass
from difflib import SequenceMatcher
from pathlib import Path


REPO_ROOT = Path(__file__).resolve().parents[4]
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
SUMMARY_LIMIT = 200
LOCALE_DIRS = ("Resources/Locale", "RobustToolbox/Resources/Locale")
LOCALE_KEY = re.compile(r"^([A-Za-z][\w-]*)\s*=", re.MULTILINE)
# Склейку вида GetString("prefix-" + id) не проверяем: полный ключ известен только во время игры.
LOCALE_USAGE = {
    ".cs": re.compile(r'(?<![\w.])(?:Loc|_loc\w*)\.GetString\(\s*"([\w-]+)"\s*[,)]'),
    ".xaml": re.compile(r"\{Loc\s+'?([\w-]+)'?\s*\}"),
}
LOCALE_PATHSPEC = ":(glob)Resources/Locale/**/*.ftl"
LOCALE_FILE = re.compile(r"Resources/Locale/[^/]+/(?P<path>.+)")
PROTOTYPES = "Resources/Prototypes/"
PROTOTYPE_ITEM = re.compile(r"^-( +)")
SHOWN_KEYS = 3
LOCALE_MESSAGES = {
    "locale-path-mismatch": "Путь перевода не совпадает с путём прототипа: {keys}. Перенесите в `{target}`.",
    "locale-string-in-prototypes": (
        "В `_prototypes` лежат только переводы сущностей с ключом `ent-…`, а это обычные строки: {keys}. "
        "Перенесите в `{target}`."
    ),
    "locale-unknown-entity": "Нет прототипа сущности, перевод не появится в игре: {keys}. Проверьте id или удалите строки.",
}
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


def check_ast_grep(changed: dict[str, set[int]]) -> set[Finding]:
    findings = set()
    paths = sorted(path for path in changed if path.endswith((".cs", ".yml")))
    for i in range(0, len(paths), FILES_PER_RUN):
        # Код 1 означает, что найдены нарушения уровня error.
        output = run([
            "ast-grep", "scan", "--config", str(AST_GREP_CONFIG), "--json=stream", *paths[i:i + FILES_PER_RUN],
        ], (0, 1))
        for match in map(json.loads, filter(None, output.split("\n"))):
            path = match["file"].replace("\\", "/")
            start = match["range"]["start"]["line"] + 1
            # У класса или метода смотрим только заголовок, иначе правка в теле поднимет старое замечание.
            header = match["text"].split("{", 1)[0].rstrip()
            touched = changed[path].intersection(range(start, start + header.count("\n") + 1))
            if touched:
                blocking = match["severity"] == "error"
                findings.add(Finding(path, min(touched), match["ruleId"], match["message"], blocking))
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


def check_locale(changed: dict[str, set[int]]) -> set[Finding]:
    usages = []
    for path, lines in changed.items():
        if not (pattern := LOCALE_USAGE.get(Path(path).suffix)):
            continue
        content = read_lines(REPO_ROOT / path)
        text = "\n".join(content)
        for match in pattern.finditer(text):
            line = text.count("\n", 0, match.start(1)) + 1
            if line in lines and not content[line - 1].lstrip().startswith("//"):
                usages.append((path, line, match[1]))
    if not usages:
        return set()

    keys = set()
    for directory in LOCALE_DIRS:
        for file in (REPO_ROOT / directory).rglob("*.ftl"):
            keys.update(LOCALE_KEY.findall("\n".join(read_lines(file))))
    if not keys:
        raise RuntimeError(f"Не найдены ключи локализации в {', '.join(LOCALE_DIRS)}")

    return {
        Finding(path, line, "missing-locale-key", f"Ключа `{key}` нет ни в одном языке, игрок увидит сам ключ.", True)
        for path, line, key in usages
        if key not in keys
    }


def get_new_locale_keys(base: str) -> dict[str, dict[str, int]]:
    """Возвращает для каждого файла FTL ключи, которых в нём раньше не было, и номера их строк."""
    merge_base = run(["git", "merge-base", base, "HEAD"]).strip()
    # Без --no-renames у перенесённого файла не было бы изменённых строк.
    diff = run([
        "git", "-c", "core.quotePath=false", "diff", "--unified=0", "--no-color", "--no-ext-diff", "--no-renames",
        "--diff-filter=AM", "--src-prefix=a/", "--dst-prefix=b/", merge_base, "--", LOCALE_PATHSPEC,
    ])
    old = {}
    for section in re.split(r"^diff --git ", diff, flags=re.MULTILINE)[1:]:
        if match := re.search(r"^\+\+\+ b/(.+?)[\t\r]*$", section, re.MULTILINE):
            old[match[1]] = set(re.findall(r"^-([A-Za-z][\w-]*)\s*=", section, re.MULTILINE))

    result = {}
    for path, lines in parse_changed_lines(diff).items():
        content = read_lines(REPO_ROOT / path)
        keys = {match[1]: line for line in sorted(lines) if (match := LOCALE_KEY.match(content[line - 1]))}
        if new := {key: line for key, line in keys.items() if key not in old[path]}:
            result[path] = new
    return result


def find_entities(ids: set[str]) -> dict[str, str]:
    """Возвращает файлы прототипов сущностей относительно Resources/Prototypes."""
    # Сначала ищем подходящие id через git: читать все прототипы с диска долго.
    output = run(["git", "-c", "core.quotePath=false", "grep", "-E", "^(-| ) *id: ", "--", f"{PROTOTYPES}*.yml"], (0, 1))
    files = {
        path for path, _, text in (line.partition(":") for line in output.splitlines())
        if text.partition("id:")[2].split("#")[0].strip(" \t\r\"'") in ids
    }
    entities = {}
    for path in files:
        item, indent = {}, ""
        for line in [*read_lines(REPO_ROOT / path), "- "]:
            if match := PROTOTYPE_ITEM.match(line):
                if item.get("type") == "entity" and item.get("id") in ids:
                    entities[item["id"]] = path.removeprefix(PROTOTYPES)
                item, indent = {}, " " + match[1]
                line = indent + line[match.end():]
            if field := re.match(rf"{indent}(type|id): *[\"']?([^\s\"'#]+)", line) if indent else None:
                item[field[1]] = field[2]
    return entities


def get_locale_path(prototype: str) -> str:
    return "_prototypes/" + prototype.lower().removesuffix(".yml") + ".ftl"


def is_locale_path_allowed(locale: str, prototype: str) -> bool:
    if locale.lower() == get_locale_path(prototype):
        return True
    # Переводы для чужих форков, например _Starlight, можно держать в своей папке.
    project = prototype.lower().split("/")[0]
    return project.startswith("_") and project != "_sunrise" and locale.lower().startswith("_prototypes/_sunrise/")


def check_locale_paths(base: str) -> set[Finding]:
    keys = get_new_locale_keys(base)
    entities = find_entities({key[4:] for new in keys.values() for key in new if key.startswith("ent-")})

    findings = set()
    for path, new in keys.items():
        locale = LOCALE_FILE.match(path)["path"]
        root = path.removesuffix(locale)
        places: dict[tuple[str, str], list[str]] = {}
        for key in new:
            if not key.startswith("ent-"):
                if "/_prototypes/" in path:
                    target = path.replace("/_prototypes/", "/_strings/")
                    places.setdefault(("locale-string-in-prototypes", target), []).append(key)
            elif not (prototype := entities.get(key[4:])):
                places.setdefault(("locale-unknown-entity", ""), []).append(key)
            elif not is_locale_path_allowed(locale, prototype):
                places.setdefault(("locale-path-mismatch", root + get_locale_path(prototype)), []).append(key)

        for (rule, target), names in places.items():
            shown = ", ".join(f"`{name}`" for name in names[:SHOWN_KEYS])
            if len(names) > SHOWN_KEYS:
                shown += f" и ещё {len(names) - SHOWN_KEYS}"
            message = LOCALE_MESSAGES[rule].format(keys=shown, target=target)
            findings.add(Finding(path, new[names[0]], rule, message, False))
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
    findings = sorted(
        check_ast_grep(changed) | check_format(changed) | check_locale(changed) | check_ui_size(changed)
        | check_locale_paths(args.base)
    )
    files = len(get_changed_lines(args.base, [*FORK_PATHSPECS, LOCALE_PATHSPEC]))
    report("Стиль кода", findings, files, args.strict)
    return int(args.strict and any(item.blocking for item in findings))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
