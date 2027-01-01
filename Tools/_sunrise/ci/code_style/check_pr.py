"""Проверяет PR целиком: версию движка, маркеры правок в ванильных файлах и правки Wizden в тех же строках."""

import argparse
import re
import subprocess
import sys
import tempfile
from collections.abc import Iterable
from dataclasses import dataclass, field
from pathlib import Path

from check_code_style import HUNK, REPO_ROOT, Finding, report, run


ENGINE = "RobustToolbox"
WIZDEN_COMMIT_URL = "https://github.com/space-wizards/space-station-14/commit/"
VANILLA_PATHSPECS = (
    ":(glob)Content.*/**/*.cs", ":(glob)Content.*/**/*.xaml", ":(glob)Resources/Prototypes/**/*.yml",
    ":(exclude,glob)**/_*/**",
    # Создаются автоматически.
    ":(exclude)Content.Server.Database/Migrations",
)
# Обычный PR меняет десятки ванильных файлов, апстрим тысячи. Сравнивать апстрим с Wizden незачем.
UPSTREAM_FILES = 300
UPSTREAM_NOTE = "похоже на апстрим, маркеры и правки Wizden не проверены"
SHOWN_COMMITS = 3
MARKER = re.compile(r"(?://|#).*\bSunrise\b", re.IGNORECASE)
MARKER_START = re.compile(r"\bSunrise\b.*\bstart\b", re.IGNORECASE)
MARKER_END = re.compile(r"\bSunrise\b.*\bend\b", re.IGNORECASE)
# Скобки, using и короткие операторы встречаются везде и место в файле не определяют.
TRIVIAL = re.compile(r"^(?:[\W_]*|(?:global )?using [^(]*;|else|return;|break;|continue;)$")


@dataclass(frozen=True)
class PullRequest:
    base: str
    head: str
    wizden: str | None
    merge_base: str


@dataclass
class Change:
    """Изменённые подряд строки и ближайшие содержательные строки вокруг них."""
    line: int
    added_lines: int = 0
    before: str = ""
    after: str = ""
    removed: set[str] = field(default_factory=set)
    added: set[str] = field(default_factory=set)

    def is_same_place(self, other: "Change") -> bool:
        return (
            bool(self.removed & (other.removed | {other.before, other.after}))
            or bool(other.removed & {self.before, self.after})
            or bool(self.before and self.after) and (self.before, self.after) == (other.before, other.after)
        )


def git(*args: str, cwd: Path = REPO_ROOT) -> str:
    return run(["git", "-c", "core.quotePath=false", *args], cwd=cwd)


def significant(lines: Iterable[str]) -> set[str]:
    return {text for line in lines if not TRIVIAL.match(text := line.strip())}


def read_file(revision: str, path: str) -> list[str] | None:
    result = subprocess.run(["git", "show", f"{revision}:{path}"], cwd=REPO_ROOT, capture_output=True)
    if result.returncode != 0:
        return None
    return result.stdout.decode("utf-8-sig", errors="replace").replace("\r\n", "\n").split("\n")


def parse_changes(diff: str) -> dict[str, list[Change]]:
    files: dict[str, list[Change]] = {}
    path = ""
    old_left = new_left = line_number = 0
    before = ""
    change: Change | None = None

    for line in diff.split("\n"):
        # Тело ханка читаем по счётчику: удалённая строка сама может начинаться с "-- a/".
        if old_left <= 0 and new_left <= 0:
            if line.startswith("+++ "):
                # У удалённого файла здесь /dev/null, сравнивать в нём нечего.
                path = line.removeprefix("+++ b/").rstrip("\t\r") if line.startswith("+++ b/") else ""
            elif match := HUNK.match(line):
                old_left, line_number, new_left = (int(group) if group is not None else 1 for group in match.groups())
                before, change = "", None
            continue
        if line.startswith("\\"):
            continue

        kind, text = line[:1] or " ", line[1:].strip()
        is_trivial = TRIVIAL.match(text)
        old_left -= kind != "+"
        new_left -= kind != "-"

        if kind == " ":
            if not is_trivial:
                before = text
                if change:
                    change.after = text
                    change = None
        else:
            # Пустая строка или скобка не разделяет правку на две.
            if change is None:
                change = Change(line_number, before=before)
                if path:
                    files.setdefault(path, []).append(change)
            if kind == "+":
                change.added_lines = line_number - change.line + 1
            if not is_trivial:
                (change.added if kind == "+" else change.removed).add(text)
        line_number += kind != "-"
    return files


def get_changes(pr: PullRequest) -> dict[str, list[Change]]:
    return parse_changes(git(
        "diff", "--unified=3", "--no-color", "--no-ext-diff", "--find-renames", "--diff-filter=MR",
        "--src-prefix=a/", "--dst-prefix=b/", pr.merge_base, pr.head, "--", *VANILLA_PATHSPECS,
    ))


def get_engine_commit(revision: str) -> str:
    return git("rev-parse", f"{revision}:{ENGINE}").strip()


def compare_engine(old: str, new: str, url: str) -> str:
    """Возвращает положение new относительно old: older, newer, diverged или missing."""
    with tempfile.TemporaryDirectory() as temp_dir:
        repo = Path(temp_dir)
        git("init", "-q", "--bare", cwd=repo)
        # Для сравнения нужны только коммиты, без файлов.
        fetch = ("fetch", "-q", "--no-tags", "--filter=tree:0", url)
        git(*fetch, old, cwd=repo)
        try:
            git(*fetch, new, cwd=repo)
        except RuntimeError:
            return "missing"

        def is_ancestor(first: str, second: str) -> bool:
            return subprocess.run(["git", "merge-base", "--is-ancestor", first, second], cwd=repo).returncode == 0

        if is_ancestor(new, old):
            return "older"
        return "newer" if is_ancestor(old, new) else "diverged"


def check_engine(pr: PullRequest) -> set[Finding]:
    old, new = get_engine_commit(pr.base), get_engine_commit(pr.head)
    # Отставшая ветка, которая сама движок не меняла, при слиянии его не откатит.
    if new in (old, get_engine_commit(pr.merge_base)):
        return set()

    url = git("config", "--blob", f"{pr.base}:.gitmodules", f"submodule.{ENGINE}.url").strip()
    message, blocking = {
        "older": ("PR откатывает движок. Верните ссылку на подмодуль из master.", True),
        "diverged": ("PR переводит движок на коммит в стороне от текущего. Верните ссылку на подмодуль из master.", True),
        "missing": (f"Нового коммита движка нет в {url}. Верните ссылку на подмодуль из master.", True),
        "newer": ("PR обновляет движок. Если это не цель PR, верните ссылку на подмодуль из master.", False),
    }[compare_engine(old, new, url)]
    return {Finding(ENGINE, 1, "engine-changed", f"{message} В master {old[:9]}, в PR {new[:9]}.", blocking)}


def get_marked_lines(content: list[str]) -> set[int]:
    marked = set()
    # Блоки бывают вложенными: конец закрывает последний открытый.
    starts = []
    for number, line in enumerate(content, 1):
        if not MARKER.search(line):
            continue
        marked.add(number)
        if MARKER_START.search(line):
            starts.append(number)
        if MARKER_END.search(line) and starts:
            marked.update(range(starts.pop(), number))
    return marked


def check_markers(pr: PullRequest, changes: dict[str, list[Change]]) -> set[Finding]:
    findings = set()
    for path, file_changes in changes.items():
        # В XAML комментарий нельзя вставить внутрь тега, поэтому маркер там стоит не всегда.
        if path.endswith(".xaml"):
            continue
        upstream, content = read_file(pr.wizden, path), read_file(pr.head, path)
        if upstream is None or content is None:
            continue

        marked, ported = get_marked_lines(content), significant(upstream)
        deleted = ported - significant(content)
        unmarked = [
            change.line for change in file_changes
            # Строки, которые есть в Wizden, перенесены из апстрима и маркера не требуют, а удалить их без маркера нельзя.
            if (change.added - ported or change.removed & deleted)
            # Маркер может стоять и на соседней строке.
            and not marked.intersection(range(change.line - 1, change.line + change.added_lines + 1))
        ]
        if unmarked:
            message = f"Правка ванильного файла без маркера `Sunrise edit` или `Sunrise added`. Таких мест в файле: {len(unmarked)}."
            findings.add(Finding(path, min(unmarked), "vanilla-edit-without-marker", message, False))
    return findings


def get_wizden_commits(pr: PullRequest, paths: list[str]) -> list[tuple[str, dict[str, list[Change]]]]:
    fork_point = subprocess.run(
        ["git", "merge-base", pr.base, pr.wizden], cwd=REPO_ROOT, capture_output=True, text=True,
    ).stdout.strip()
    log = git(
        "log", "--no-merges", "--no-color", "--no-ext-diff", "--no-renames", "-p", "--unified=3",
        # В неполной истории CI общего предка нет, а крайний коммит выглядит как создание всех файлов.
        "--min-parents=1", "--abbrev=12", f"{fork_point}..{pr.wizden}" if fork_point else pr.wizden,
        "--src-prefix=a/", "--dst-prefix=b/", "--format=%x00%s, %cs " + WIZDEN_COMMIT_URL + "%h", "--", *paths,
    )
    commits = []
    for entry in log.split("\0")[1:]:
        title, _, diff = entry.partition("\n")
        commits.append((title, parse_changes(diff)))
    return commits


def is_missing_in_fork(theirs: Change, base: set[str], head: set[str]) -> bool:
    if theirs.removed and not theirs.removed & base:
        return False
    # Правка уже есть в master или её переносит сам PR.
    return bool(theirs.added - base or theirs.removed) and (not theirs.added or bool(theirs.added - head))


def check_wizden(pr: PullRequest, changes: dict[str, list[Change]]) -> set[Finding]:
    contents = {
        path: tuple(significant(read_file(revision, path) or ()) for revision in (pr.base, pr.head)) for path in changes
    }
    places: dict[str, tuple[int, list[str]]] = {}
    for title, files in get_wizden_commits(pr, sorted(changes)):
        for path, theirs in files.items():
            missing = [change for change in theirs if is_missing_in_fork(change, *contents[path])]
            lines = [our.line for our in changes[path] if any(our.is_same_place(their) for their in missing)]
            if lines:
                line, titles = places.setdefault(path, (min(lines), []))
                titles.append(title)

    findings = set()
    for path, (line, titles) in places.items():
        rest = f" и ещё {len(titles) - SHOWN_COMMITS}" if len(titles) > SHOWN_COMMITS else ""
        message = f"Wizden уже менял эти строки, проверьте, не перенести ли их правку: {'; '.join(titles[:SHOWN_COMMITS])}{rest}"
        findings.add(Finding(path, line, "already-changed-in-wizden", message, False))
    return findings


def check_vanilla(pr: PullRequest) -> set[Finding]:
    changes = get_changes(pr)
    if not changes:
        return set()
    if len(changes) > UPSTREAM_FILES:
        print(f"PR меняет ванильных файлов: {len(changes)}, {UPSTREAM_NOTE}.")
        return set()
    return check_markers(pr, changes) | check_wizden(pr, changes)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base", required=True, help="ветка, в которую вливается PR")
    parser.add_argument("--head", default="HEAD", help="последний коммит PR")
    parser.add_argument("--wizden", help="ветка master Wizden, без неё проверяется только движок")
    parser.add_argument("--strict", action="store_true", help="завершиться с ошибкой, если есть блокирующие замечания")
    args = parser.parse_args()

    pr = PullRequest(args.base, args.head, args.wizden, git("merge-base", args.base, args.head).strip())
    findings = check_engine(pr)
    if pr.wizden:
        findings |= check_vanilla(pr)
    else:
        print("Ветка Wizden не указана: маркеры и правки Wizden не проверены.")

    files = len(git("diff", "--no-renames", "--name-only", pr.merge_base, pr.head).splitlines())
    report("Проверка PR", sorted(findings), files, args.strict)
    return int(args.strict and any(item.blocking for item in findings))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
