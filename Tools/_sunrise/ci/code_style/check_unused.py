"""Ищет в новых строках форка то, чем никто не пользуется: события без подписчиков, настройки и методы."""

import argparse
import re
import sys
from collections import defaultdict
from collections.abc import Iterator
from pathlib import PurePath

from check_code_style import FORK_DIRS, REPO_ROOT, Finding, get_changed_lines, read_lines, report
from check_locale import grep, remove_comments


SOURCES = [f":(glob)Content.{side}/**/{fork}/**/*.cs" for side in ("Client", "Server", "Shared") for fork in FORK_DIRS]
# Ограничение длины командной строки в Windows.
NAMES_PER_RUN = 500
SHOWN_NAMES = 5
ATTRIBUTES = r"(?:\[[^\n]*\]\s*)*"
MODIFIERS = r"(?:(?:public|private|protected|internal|static|async|sealed|readonly|required|partial|unsafe|new)\s+)+"
TYPE = re.compile(r"\b(?:class|struct|record|interface|enum)\s+(\w+)")
EVENT = re.compile(r"^[ \t]*(?!.*\babstract\b)[\w \t]*\b(?:class|struct|record)[ \t]+(?P<name>\w+Event)\b", re.MULTILINE)
DATA_FIELD = re.compile(
    rf"^[ \t]*{ATTRIBUTES}\[[^\n]*\b(?:Include)?DataField\b[^\n]*\]\s*{ATTRIBUTES}{MODIFIERS}[^\n;={{]*?\b(?P<name>\w+)\s*[=;{{]",
    re.MULTILINE,
)
# Методы override и virtual относятся к базовому классу.
METHOD = re.compile(
    rf"^[ \t]*{MODIFIERS}(?!delegate\b|override\b|virtual\b|abstract\b|const\b|event\b)"
    r"[\w.]+(?:<[^\n(=]*>)?[?\[\],]*[ \t]+(?P<name>\w+)(?:<[^\n(=]*>)?\(",
    re.MULTILINE,
)
# Создание события и его объявление ещё не значат, что событие кто-то ждёт.
EVENT_MENTION = r"\bnew\s+{0}\b|\b(?:class|struct|record)\s+{0}\b|\b(?:public|private|internal)\s+{0}\(|^\s*{0}\s+\w+\s*="
METHOD_MENTION = rf"^\s*{MODIFIERS}[^=;(]*\b{{0}}(?:<[^(]*>)?\("
RULES = {
    "unused-event": (EVENT, EVENT_MENTION, "На событие никто не подписан: {names}. Удалите его или напишите в PR, где будет подписчик."),
    "unused-data-field": (DATA_FIELD, None, "Значение задаётся в прототипе, но код его не читает: {names}. Используйте его или удалите."),
    "unused-method": (METHOD, METHOD_MENTION, "Метод никто не вызывает: {names}. Удалите его или напишите в PR, для чего он нужен."),
}


def read_code(path: str) -> str:
    """Читает файл без комментариев, номера строк сохраняются."""
    return remove_comments("\n".join(read_lines(REPO_ROOT / path)), PurePath(path).suffix)


def needs_no_caller(text: str, method: re.Match) -> bool:
    """Метод с атрибутом вызывает движок, а конструктор и запись с параметрами только похожи на метод."""
    return text[:method.start()].rstrip().endswith("]") or method["name"] in TYPE.findall(text)


def find_declarations(base: str) -> tuple[dict[tuple[str, str], dict[str, int]], int]:
    """Возвращает по файлам и правилам объявленные в изменённых строках имена и число проверенных файлов."""
    declarations = defaultdict(dict)
    changed = get_changed_lines(base, SOURCES)
    for path, lines in changed.items():
        text = read_code(path)
        for rule, (pattern, _, _) in RULES.items():
            for match in pattern.finditer(text):
                name, line = match["name"], text.count("\n", 0, match.start("name")) + 1
                if line in lines and not (rule == "unused-method" and needs_no_caller(text, match)):
                    declarations[path, rule].setdefault(name, line)
    return declarations, len(changed)


def find_mentions(names: set[str]) -> Iterator[tuple[str, str, str]]:
    """Возвращает имя, файл и строку кода, где оно встречается."""
    ordered = sorted(names)
    paths = set()
    for i in range(0, len(ordered), NAMES_PER_RUN):
        pattern = rf"\b({'|'.join(ordered[i:i + NAMES_PER_RUN])})\b"
        paths.update(line.partition(":")[0] for line in grep(pattern, ":(glob)Content.*/**/*.cs", ":(glob)Content.*/**/*.xaml"))
    for path in paths:
        for text in read_code(path).split("\n"):
            for name in names.intersection(re.findall(r"\w+", text)):
                yield name, path, text


def is_used(rule: str, name: str, path: str, mentions: list[tuple[str, str]]) -> bool:
    ignored = RULES[rule][1]
    if ignored is None:
        return len(mentions) > 1
    # Метод, объявленный и в другом файле, обычно реализует интерфейс, и вызывать его может движок.
    return any(not re.search(ignored.format(name), text) or rule == "unused-method" and file != path for file, text in mentions)


def check_unused(base: str) -> tuple[set[Finding], int]:
    declarations, files = find_declarations(base)
    mentions = defaultdict(list)
    for name, path, text in find_mentions({name for names in declarations.values() for name in names}):
        mentions[name].append((path, text))

    findings = set()
    for (path, rule), names in declarations.items():
        if unused := [name for name in names if not is_used(rule, name, path, mentions[name])]:
            rest = f" и ещё {len(unused) - SHOWN_NAMES}" if len(unused) > SHOWN_NAMES else ""
            shown = ", ".join(f"`{name}`" for name in unused[:SHOWN_NAMES]) + rest
            findings.add(Finding(path, min(map(names.get, unused)), rule, RULES[rule][2].format(names=shown), False))
    return findings, files


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base", required=True, help="ревизия, с которой сравнивается рабочая копия")
    parser.add_argument("--strict", action="store_true", help="завершиться с ошибкой, если есть блокирующие замечания")
    args = parser.parse_args()

    findings, files = check_unused(args.base)
    report("Неиспользуемый код", sorted(findings), files, args.strict)
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
