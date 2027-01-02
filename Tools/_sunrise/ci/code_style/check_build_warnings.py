"""Показывает предупреждения сборки только из строк, изменённых относительно базовой ревизии."""

import argparse
import re
import sys
from pathlib import Path

from check_code_style import Finding, get_changed_lines, report


# Путь берём от папки проекта: журнал может быть собран на другой машине.
WARNING = re.compile(
    r"(?:^|[\\/\s])(?P<path>Content\.[^\\/:]+[\\/][^:]+?)\((?P<line>\d+),\d+(?:,(?P<end>\d+),\d+)?\): "
    r"warning (?P<code>\w+): (?P<message>.*?)(?: \[[^\[\]]+\])?$",
    re.MULTILINE,
)
UNUSED_USING = "IDE0005"
UNUSED_USING_MESSAGE = "Этот using не используется, удалите его."
PATHSPECS = [":(glob)Content.*/**/*.cs", ":(glob)Content.*/**/*.xaml"]


def find_warnings(log: str, changed: dict[str, set[int]]) -> set[Finding]:
    findings = set()
    for match in WARNING.finditer(log.replace("\r", "")):
        path = match["path"].replace("\\", "/")
        first = int(match["line"])
        last, message = first, match["message"]
        if match["code"] == UNUSED_USING:
            # Соседние using анализатор объединяет в одно сообщение.
            last, message = int(match["end"] or first), UNUSED_USING_MESSAGE
        for line in changed.get(path, set()).intersection(range(first, last + 1)):
            findings.add(Finding(path, line, match["code"], message, False))
    return findings


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--log", required=True, type=Path, help="вывод dotnet build")
    parser.add_argument("--base", required=True, help="ревизия, с которой сравнивается рабочая копия")
    args = parser.parse_args()

    changed = get_changed_lines(args.base, PATHSPECS)
    log = args.log.read_text(encoding="utf-8-sig", errors="replace")
    report("Предупреждения сборки", sorted(find_warnings(log, changed)), len(changed), False)
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
