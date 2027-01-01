"""Собирает замечания всех проверок PR в один комментарий и обновляет его. Запускается из sunrise-pr-comment.yml."""

import argparse
import json
import re
import sys
import tempfile
from collections import Counter, defaultdict
from dataclasses import dataclass, field
from pathlib import Path
from urllib.parse import quote

from check_code_style import Finding, run
from check_open_prs import escape_markdown, get_kind


ARTIFACT = "pr-findings"
MARKER = "<!-- pr-findings:v1 -->"
# Скрипт, его workflow и название для людей. В этом же порядке идут замечания одного вида.
CHECKS = {
    "check_pr": ("PR Review Checks", "маркеры и правки Wizden"),
    "check_code_style": ("Code Style", "стиль кода"),
    "check_locale": ("Code Style", "локализация"),
    "check_unused": ("Code Style", "неиспользуемый код"),
    "check_build_warnings": ("Build & Test Debug", "предупреждения сборки"),
}
# Порядок совпадает с get_kind().
ICONS = ("❌", "⚠️", "✏️")
KINDS = (
    ("ошибка", "ошибки", "ошибок"),
    ("предупреждение", "предупреждения", "предупреждений"),
    ("строка с неверными отступами", "строки с неверными отступами", "строк с неверными отступами"),
)
SHOWN_GROUPS = 8
SHOWN_PLACES = 3
MAX_MESSAGE = 600
# Комментарий на GitHub не может быть длиннее 65536 символов, остаток нужен для заголовка и ссылок.
MAX_LIST = 60000
COMMIT = re.compile(r"[0-9a-f]{40}")
# Единственная ссылка, которую пропускаем из текста замечания.
WIZDEN_COMMIT = re.compile(r"https:\u200b(//github\.com/space-wizards/space-station-14/commit/([0-9a-f]{12,40}))\b")


@dataclass
class Result:
    check: str
    url: str = ""
    is_running: bool = False
    # Merge-коммит, который смотрела проверка. Номера строк относятся к нему. Пусто, если результата нет.
    commit: str = ""
    findings: list[Finding] = field(default_factory=list)


def gh(*args: str) -> str:
    return run(["gh", *args])


def find_pull(repository: str, head: str, sha: str) -> int | None:
    pulls = json.loads(gh("api", "--method", "GET", f"repos/{repository}/pulls", "-f", "state=open", "-f", f"head={head}"))
    return next((pull["number"] for pull in pulls if pull["head"]["sha"] == sha), None)


def load_result(path: Path, result: Result) -> None:
    """Читает результат проверки. Файл создан кодом из PR, поэтому испорченный файл считаем отсутствующим."""
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
        findings = [
            Finding(str(item["path"]), int(item["line"]), str(item["rule"]), str(item["message"]), item["blocking"] is True)
            for item in data["findings"]
        ]
        if COMMIT.fullmatch(data["commit"]):
            result.commit, result.findings = data["commit"], findings
    # Испортить файл можно по-разному: бесконечность вместо строки, слишком глубокая вложенность.
    except Exception as error:
        print(f"{path.name} не прочитан: {type(error).__name__}", file=sys.stderr)


def get_results(repository: str, sha: str) -> list[Result]:
    query = ("-f", f"head_sha={sha}", "-f", "event=pull_request", "-f", "per_page=100")
    runs = {}
    for item in json.loads(gh("api", "--method", "GET", f"repos/{repository}/actions/runs", *query))["workflow_runs"]:
        # Сначала идут новые запуски.
        runs.setdefault(item["name"], item)

    results = []
    with tempfile.TemporaryDirectory() as temp_dir:
        for check, (workflow, _) in CHECKS.items():
            if not (item := runs.get(workflow)):
                results.append(Result(check, is_running=True))
                continue
            folder = Path(temp_dir, str(item["id"]))
            if not folder.exists():
                folder.mkdir()
                artifacts = json.loads(gh("api", f"repos/{repository}/actions/runs/{item['id']}/artifacts?name={ARTIFACT}"))
                if artifacts["artifacts"]:
                    gh("run", "download", str(item["id"]), "--repo", repository, "--name", ARTIFACT, "--dir", str(folder))
            result = Result(check, item["html_url"], item["status"] != "completed")
            load_result(folder / f"{check}.json", result)
            results.append(result)
    return results


def count(amount: int, forms: tuple[str, str, str]) -> str:
    one, few, many = forms
    if amount % 100 in range(11, 15):
        return f"{amount} {many}"
    return f"{amount} {one if amount % 10 == 1 else few if amount % 10 in (2, 3, 4) else many}"


def count_kinds(findings: list[Finding]) -> str:
    amounts = Counter(map(get_kind, findings))
    return ", ".join(count(amounts[kind], forms) for kind, forms in enumerate(KINDS) if amounts[kind])


def format_message(message: str) -> str:
    """Оставляет от разметки только код в обратных кавычках: текст пришёл из PR и не должен звать людей или давать ссылки."""
    # Несколько кавычек подряд закрываются только такой же серией, поэтому оставляем одиночные.
    message = re.sub("`+", "`", " ".join(message.split()))
    if len(message) > MAX_MESSAGE:
        message = message[:MAX_MESSAGE] + "…"
    if message.count("`") % 2:
        message += "`"
    parts = message.split("`")
    for i in range(0, len(parts), 2):
        # Невидимый пробел не даёт GitHub превратить текст в упоминание или ссылку.
        text = re.sub(r"@|#(?=\d)|www|:(?=//)", "\\g<0>\u200b", escape_markdown(parts[i]))
        parts[i] = WIZDEN_COMMIT.sub(r"[\2](https:\1)", text)
    return "`".join(parts)


def format_place(item: Finding, repository: str, commit: str) -> str:
    # Ссылка на подмодуль ведёт в никуда.
    if "/" not in item.path:
        return f"`{item.path.replace('`', '')}`"
    name = escape_markdown(f"{item.path.rsplit('/', 1)[-1]}:{item.line}")
    return f"[{name}](https://github.com/{repository}/blob/{commit}/{quote(item.path)}#L{item.line})"


def format_groups(results: list[Result], repository: str) -> list[tuple[str, list[Finding]]]:
    """Собирает замечания с одинаковым текстом в один пункт: сначала ошибки, в конце отступы."""
    groups = defaultdict(list)
    for order, result in enumerate(results):
        for item in result.findings:
            groups[get_kind(item), order, item.rule, item.message].append((item, format_place(item, repository, result.commit)))

    lines = []
    for (kind, _, rule, message), places in sorted(groups.items(), key=lambda pair: (*pair[0][:2], -len(pair[1]), *pair[0][2:])):
        shown = ", ".join(place for _, place in places[:SHOWN_PLACES])
        rest = f" и ещё {len(places) - SHOWN_PLACES}" if len(places) > SHOWN_PLACES else ""
        rule = re.sub(r"[^\w-]", "", rule)
        lines.append((f"- {ICONS[kind]} {format_message(message)} `{rule}`<br>{shown}{rest}", [item for item, _ in places]))
    return lines


def take_fitting(groups: list[tuple[str, list[Finding]]]) -> list[tuple[str, list[Finding]]]:
    """Возвращает первые пункты, которые поместятся в комментарий."""
    length = 0
    for i, (text, _) in enumerate(groups):
        length += len(text) + 1
        if length > MAX_LIST:
            return groups[:i]
    return groups


def render(results: list[Result], repository: str, sha: str, has_comment: bool) -> str | None:
    """Возвращает текст комментария или None, если писать не о чем."""
    findings = [item for result in results for item in result.findings]
    if not findings and not has_comment:
        return None

    running = [CHECKS[result.check][1] for result in results if result.is_running and not result.commit]
    failed = [f"[{CHECKS[result.check][1]}]({result.url})" for result in results if not result.is_running and not result.commit]
    if findings:
        title = count_kinds(findings)
    else:
        title = "замечаний пока нет" if running else "замечаний нет, но проверено не всё" if failed else "всё исправлено ✅"
    lines = [MARKER, f"### Автопроверка: {title}", ""]

    if findings:
        lines += [
            "Проверены только строки, изменённые в этом PR. Скрипты могут ошибаться: если замечание неверное, "
            "исправлять его не нужно, ответьте здесь, почему.", "",
        ]
        groups = format_groups(results, repository)
        fitting = take_fitting(groups)
        lines += [text for text, _ in fitting[:SHOWN_GROUPS]]
        if hidden := groups[len(fitting[:SHOWN_GROUPS]):]:
            rest = count_kinds([item for _, items in hidden for item in items])
            lines += ["", f"<details><summary>Остальное: {rest}</summary>", "", *(text for text, _ in fitting[SHOWN_GROUPS:])]
            if len(fitting) < len(groups):
                lines.append("- Остальные замечания есть в полных списках.")
            lines += ["", "</details>"]
        lines.append("")

    notes = [f"Коммит {sha[:11]}."]
    if running:
        notes.append(f"Ещё идёт: {', '.join(running)}.")
    if failed:
        notes.append(f"Не удалось проверить: {', '.join(failed)}.")
    urls = {CHECKS[result.check][0]: result.url for result in results if result.findings}
    if urls:
        notes.append("Полные списки: " + ", ".join(f"[{escape_markdown(name)}]({url})" for name, url in urls.items()) + ".")
    notes.append("Комментарий обновляется сам.")
    return "\n".join([*lines, f"<sub>{' '.join(notes)}</sub>", ""])


def find_comment(repository: str, number: int) -> str:
    own = f'.[] | select(.user.login == "github-actions[bot]" and (.body | startswith("{MARKER}"))) | .id'
    ids = gh("api", "--paginate", f"repos/{repository}/issues/{number}/comments?per_page=100", "--jq", own).split()
    return ids[0] if ids else ""


def publish(repository: str, number: int, comment: str, body: str) -> None:
    method, path = ("PATCH", f"issues/comments/{comment}") if comment else ("POST", f"issues/{number}/comments")
    with tempfile.TemporaryDirectory() as temp_dir:
        payload = Path(temp_dir, "body.json")
        payload.write_text(json.dumps({"body": body}), encoding="utf-8")
        gh("api", "--method", method, f"repos/{repository}/{path}", "--input", str(payload))


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repository", required=True, help="репозиторий, в котором открыт PR")
    parser.add_argument("--head", required=True, help="владелец и ветка PR, например owner:branch")
    parser.add_argument("--sha", required=True, help="последний коммит PR")
    parser.add_argument("--print", action="store_true", help="напечатать комментарий, а не публиковать")
    args = parser.parse_args()

    if not (number := find_pull(args.repository, args.head, args.sha)):
        print(f"Открытый PR с коммитом {args.sha} не найден: в ветке есть новый коммит, комментарий обновит его проверка.")
        return 0
    comment = find_comment(args.repository, number)
    body = render(get_results(args.repository, args.sha), args.repository, args.sha, bool(comment))
    if body is None:
        print(f"В PR #{number} замечаний нет.")
    elif args.print:
        print(body)
    else:
        publish(args.repository, number, comment, body)
        print(f"Комментарий в PR #{number} обновлён.")
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
