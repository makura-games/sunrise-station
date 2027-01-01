"""Прогоняет проверки по всем открытым PR и собирает результат в одну таблицу. Ветки PR не меняет."""

import argparse
import json
import os
import re
import subprocess
import sys
import tempfile
from collections import Counter
from collections.abc import Iterator
from concurrent.futures import ThreadPoolExecutor, as_completed
from contextlib import contextmanager
from dataclasses import dataclass, field
from itertools import count
from pathlib import Path
from queue import SimpleQueue
from urllib.parse import unquote
from urllib.request import Request, urlopen

from check_code_style import FORMAT_RULE, REPO_ROOT, Finding, run
from check_pr import UPSTREAM_NOTE


SCRIPT_DIR = Path(__file__).resolve().parent
CHECKS = {"check_pr.py": True, "check_code_style.py": False, "check_unused.py": False, "check_locale.py": True}
CHECKED_FILES = ("/.editorconfig", "/Content.*/", "/Resources/Prototypes/", "/Resources/Locale/")
GIT_CONFIG = {
    # Хук post-checkout из BuildChecker запустил бы скрипт из чужого PR.
    "core.hooksPath": "/dev/null",
    "core.sparseCheckout": "true",
    "core.sparseCheckoutCone": "false",
    "core.longPaths": "true",
    # Иначе git может начать переупаковку репозитория посреди проверки.
    "gc.auto": "0",
}
ANNOTATION = re.compile(r"::(error|warning) file=(.*?),line=(\d+),title=(.*?)::(.*)")
PAGE_SIZE = 100
# Сводка запуска в GitHub Actions не может быть больше 1 МБ.
SHOWN_FINDINGS = 10
# Отступы считаем отдельно: их много, и серьёзные ошибки среди них теряются.
KINDS = ("ошибок", "предупреждений", "отступов")


def get_kind(item: Finding) -> int:
    """Возвращает номер вида замечания в KINDS."""
    return 2 if item.rule == FORMAT_RULE else 0 if item.blocking else 1


@dataclass
class PullRequest:
    number: int
    title: str
    author: str
    url: str
    head: str
    draft: bool
    conflict: bool = False
    upstream: bool = False
    findings: list[Finding] = field(default_factory=list)
    failures: list[str] = field(default_factory=list)

    @property
    def amounts(self) -> list[int]:
        kinds = Counter(map(get_kind, self.findings))
        return [kinds[kind] for kind in range(len(KINDS))]

    @property
    def summary(self) -> str:
        return f"#{self.number}: " + ", ".join(f"{name} {amount}" for name, amount in zip(KINDS, self.amounts))

    @property
    def state(self) -> str:
        return ", ".join(filter(None, ("черновик" if self.draft else "", "конфликт" if self.conflict else ""))) or "готов"


def git(*args: str, cwd: Path = REPO_ROOT) -> str:
    return run(["git", *args], cwd=cwd).strip()


def get_pull_requests(remote: str, branch: str, token: str | None) -> list[PullRequest]:
    repository = re.search(r"([^/:]+/[^/:]+?)(?:\.git)?/?$", git("remote", "get-url", remote))[1]
    api = os.environ.get("GITHUB_API_URL", "https://api.github.com")
    headers = {"Authorization": f"Bearer {token}"} if token else {}
    pulls = []
    for page in count(1):
        url = f"{api}/repos/{repository}/pulls?state=open&base={branch}&per_page={PAGE_SIZE}&page={page}"
        with urlopen(Request(url, headers=headers), timeout=60) as response:
            items = json.load(response)
        pulls += [
            PullRequest(
                item["number"], item["title"], (item["user"] or {}).get("login", "ghost"), item["html_url"],
                item["head"]["sha"], item["draft"],
            )
            for item in items
        ]
        if len(items) < PAGE_SIZE:
            return pulls


@contextmanager
def create_worktrees(amount: int, commit: str) -> Iterator[SimpleQueue]:
    """Создаёт временные рабочие копии только с теми файлами, которые читают проверки."""
    worktrees, paths = SimpleQueue(), []
    with tempfile.TemporaryDirectory(prefix="pr-checks-", ignore_cleanup_errors=True) as temp_dir:
        try:
            for i in range(amount):
                path = Path(temp_dir, f"pr-checks-{i}")
                git("worktree", "add", "-q", "--detach", "--no-checkout", str(path), commit)
                paths.append(path)
                patterns = Path(git("rev-parse", "--path-format=absolute", "--git-path", "info/sparse-checkout", cwd=path))
                patterns.parent.mkdir(exist_ok=True)
                patterns.write_text("\n".join(CHECKED_FILES) + "\n", encoding="utf-8")
                worktrees.put(path)
            yield worktrees
        finally:
            for path in paths:
                git("worktree", "remove", "--force", str(path))


def has_conflict(base: str, head: str) -> bool:
    command = ["git", "merge-tree", "--write-tree", "--name-only", base, head]
    result = subprocess.run(command, cwd=REPO_ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace")
    if result.returncode not in (0, 1):
        raise RuntimeError(result.stderr)
    return result.returncode == 1


def run_check(script: str, arguments: list[str], worktree: Path) -> tuple[list[Finding], bool]:
    """Возвращает замечания и признак того, что ванильные файлы пропущены как апстрим."""
    result = subprocess.run(
        [sys.executable, str(SCRIPT_DIR / script), *arguments, "--strict"], cwd=REPO_ROOT, capture_output=True, text=True,
        # С GITHUB_ACTIONS скрипт отмечает, какие замечания блокирующие.
        encoding="utf-8", errors="replace", env={**os.environ, "CHECKED_ROOT": str(worktree), "GITHUB_ACTIONS": "true"},
    )
    findings = [
        Finding(unquote(match[2]), int(match[3]), match[4], unquote(match[5]), match[1] == "error")
        for line in result.stdout.split("\n") if (match := ANNOTATION.fullmatch(line))
    ]
    if result.returncode != int(any(item.blocking for item in findings)):
        raise RuntimeError(result.stderr)
    return findings, UPSTREAM_NOTE in result.stdout


def check(pr: PullRequest, base: str, wizden: str, worktrees: SimpleQueue) -> None:
    worktree = worktrees.get()
    try:
        pr.conflict = has_conflict(base, pr.head)
        git("checkout", "-q", "--force", "--detach", pr.head, cwd=worktree)
        for script, needs_wizden in CHECKS.items():
            arguments = ["--base", base, *(["--wizden", wizden] if needs_wizden else [])]
            try:
                findings, upstream = run_check(script, arguments, worktree)
                pr.findings += findings
                pr.upstream |= upstream
            except RuntimeError as error:
                pr.failures.append(f"`{script}` не выполнена: {get_last_line(error)}")
    except RuntimeError as error:
        pr.failures.append(f"PR не удалось открыть: {get_last_line(error)}")
    finally:
        worktrees.put(worktree)


def get_last_line(error: RuntimeError) -> str:
    return escape_markdown((str(error).strip().splitlines() or ["без сообщения"])[-1])


def escape_markdown(text: str) -> str:
    return re.sub(r"([\\`*_\[\]<>|~])", r"\\\1", text)


def describe(pr: PullRequest) -> str:
    rules = Counter(item.rule for item in sorted(pr.findings, key=get_kind) if item.rule != FORMAT_RULE)
    notes = [*pr.failures, UPSTREAM_NOTE] if pr.upstream else pr.failures
    return ", ".join([*notes, *(f"`{rule}`" + (f" ×{amount}" if amount > 1 else "") for rule, amount in rules.items())])


def render(pulls: list[PullRequest], limit: int | None) -> str:
    # Сверху то, что можно смотреть сейчас. Среди таких PR раньше идут те, которые пора вернуть автору.
    pulls = sorted(pulls, key=lambda pr: (pr.draft, pr.conflict, *(-amount for amount in pr.amounts), pr.number))
    with_errors = sum(pr.amounts[0] > 0 for pr in pulls)
    clean = sum(not (pr.findings or pr.failures or pr.upstream) for pr in pulls)
    lines = [
        "## Открытые PR", "", f"Проверено PR: {len(pulls)}, с ошибками: {with_errors}, без замечаний: {clean}.", "",
        "| PR | Автор | Состояние | Ошибки | Предупреждения | Отступы | Правила |", "| --- | --- | --- | --- | --- | --- | --- |",
    ]
    for pr in pulls:
        title = f"[#{pr.number}]({pr.url}) {escape_markdown(pr.title)}"
        cells = [title, escape_markdown(pr.author), pr.state, *map(str, pr.amounts), describe(pr)]
        lines.append(f"| {' | '.join(cells)} |")

    for pr in pulls:
        if not pr.findings:
            continue
        lines += ["", f"<details><summary>{pr.summary}</summary>", ""]
        for item in sorted(pr.findings, key=lambda item: (get_kind(item), item))[:limit]:
            level = "**Ошибка** " if get_kind(item) == 0 else ""
            message = item.message.replace("\n", " ")
            lines.append(f"- {level}`{item.path}:{item.line}` `{item.rule}`: {message}")
        if limit and len(pr.findings) > limit:
            lines.append(f"- И ещё {len(pr.findings) - limit}.")
        lines += ["", "</details>"]
    return "\n".join(lines) + "\n"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base", default="upstream/master", help="удалённый репозиторий и ветка, в которую вливаются PR")
    parser.add_argument("--wizden", default="wizden/master", help="ветка master Wizden")
    parser.add_argument("--pr", type=int, nargs="+", metavar="НОМЕР", help="проверить только эти PR")
    parser.add_argument("--skip-drafts", action="store_true", help="пропустить черновики")
    parser.add_argument("--jobs", type=int, default=min(4, os.cpu_count() or 1), help="сколько PR проверять одновременно")
    parser.add_argument("--output", type=Path, help="файл, в который дописать таблицу, по умолчанию она печатается")
    args = parser.parse_args()

    # Токен нужен только для списка PR, проверкам его не передаём.
    token = os.environ.pop("GITHUB_TOKEN", None)
    os.environ.pop("GITHUB_STEP_SUMMARY", None)
    os.environ["GIT_CONFIG_COUNT"] = str(len(GIT_CONFIG))
    for i, (key, value) in enumerate(GIT_CONFIG.items()):
        os.environ[f"GIT_CONFIG_KEY_{i}"], os.environ[f"GIT_CONFIG_VALUE_{i}"] = key, value

    remote, _, branch = args.base.partition("/")
    pulls = [
        pr for pr in get_pull_requests(remote, branch, token)
        if (not args.pr or pr.number in args.pr) and not (args.skip_drafts and pr.draft)
    ]
    if missing := set(args.pr or ()) - {pr.number for pr in pulls}:
        print(f"Нет среди открытых PR в {branch}: {', '.join(map(str, sorted(missing)))}", file=sys.stderr)
    if not pulls:
        return 1
    git("fetch", "-q", "--no-tags", "--no-recurse-submodules", remote, branch, *(pr.head for pr in pulls))
    base = git("rev-parse", args.base)

    with create_worktrees(min(args.jobs, len(pulls)), base) as worktrees, ThreadPoolExecutor(args.jobs) as executor:
        tasks = {executor.submit(check, pr, base, args.wizden, worktrees): pr for pr in pulls}
        try:
            for done, task in enumerate(as_completed(tasks), 1):
                task.result()
                print(f"[{done}/{len(pulls)}] {tasks[task].summary}", file=sys.stderr)
        except BaseException:
            executor.shutdown(cancel_futures=True)
            raise

    report = render(pulls, None if args.pr else SHOWN_FINDINGS)
    if args.output:
        with open(args.output, "a", encoding="utf-8") as file:
            file.write(report)
    else:
        print(report)
    return int(any(pr.failures for pr in pulls))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    sys.exit(main())
