"""Проверяет локализацию в строках, изменённых относительно базовой ревизии: ключи, место в папках, наличие перевода."""

import argparse
import re
import sys
from collections import defaultdict
from pathlib import Path

from check_code_style import (
    FORK_DIRS, FORK_PATHSPECS, REPO_ROOT, Finding, get_changed_lines, parse_changed_lines, read_lines, report, run,
)


LOCALE = "Resources/Locale/"
PROTOTYPES = "Resources/Prototypes/"
LOCALE_PATHSPEC = f":(glob){LOCALE}**/*.ftl"
FORK_PROTOTYPES = [f":(glob){PROTOTYPES}**/{fork}/**/*.yml" for fork in FORK_DIRS]
ENGINE_LOCALE = f"RobustToolbox/{LOCALE}"
# Игра идёт на русском, английский запасной.
CULTURES = {"ru-RU": "en-US", "en-US": "ru-RU"}
CONTAINERS = ("_prototypes", "_strings")
EMPTY_TREE = "4b825dc642cb6eb9a060e54bf8d69288fbee4904"

KEY = re.compile(r"\ufeff?([A-Za-z][\w-]*)\s*=")
PROTOTYPE_ID = re.compile(r"(?:- +| {2,4})id: *[\"']?([^\s\"'#]+)")
PROTOTYPE_START = re.compile(r"-( +)")
PROTOTYPE_FIELD = re.compile(r"( +)(type|id|name|parent|abstract): *(.+)")
MARKER = re.compile(r"\s*#.*\bsunrise[ -]?(?:edit|added|start|end)\b", re.IGNORECASE)
# Имена таких сущностей игрок не видит. Ищем в пути, id и родителе.
HIDDEN_ENTITY = re.compile(
    r"MindRole|GhostRole|Spawner|SpawnPoint|Marker|Effect|Bullet|Pellet|Projectile|Beam|Dummy|Appearance|/Stations/"
)
# Описания команд: ключ собирает движок.
ENGINE_KEY = re.compile(r"(?:cmd|command)-")
# Склейку вида GetString("prefix-" + id) не проверяем: полный ключ известен только во время игры.
USAGE = {
    ".cs": re.compile(r'(?<![\w.])(?:Loc|_loc\w*)\.GetString\(\s*"([\w-]+)"\s*[,)]'),
    ".xaml": re.compile(r"\{Loc\s+'?([\w-]+)'?\s*\}"),
}
# Строки ищем вместе с комментариями: `//` внутри строки, например в ссылке, комментарием не является.
# Строка вида """…""" идёт раньше обычной, иначе она распадётся на пустую строку и код.
COMMENT = {
    ".cs": re.compile(r"""//.*|/\*[\s\S]*?\*/|("{3,})[\s\S]*?\1|@"(?:[^"]|"")*"|"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])+'"""),
    ".xaml": re.compile(r"<!--[\s\S]*?-->"),
}
SHOWN_KEYS = 3
MESSAGES = {
    "locale-path-mismatch": "Путь перевода не совпадает с путём прототипа: {keys}. Перенесите в `{target}`.",
    "locale-unknown-entity": "Нет прототипа сущности, перевод не появится в игре: {keys}. Проверьте id или удалите строки.",
    "locale-string-in-prototypes": (
        "В `_prototypes` лежат только переводы сущностей с ключом `ent-…`, а это обычные строки: {keys}. "
        "Перенесите в `{target}`."
    ),
    "locale-string-in-vanilla-file": "Строки форка в ванильном файле: {keys}. Перенесите в `{target}`.",
    "locale-one-language": "Строки есть только на одном языке: {keys}. Добавьте их и в `{target}`.",
    "locale-unused-key": "Ключи не встречаются ни в коде, ни в прототипах: {keys}. Если код не собирает их на ходу, удалите.",
    "locale-untranslated-entity": "У новых сущностей нет русского имени: {keys}. Добавьте `ent-…` в `{target}`.",
}


def get_culture(path: str) -> str:
    return path.removeprefix(LOCALE).split("/")[0]


def get_project(path: str) -> str:
    """Возвращает папку форка, в которой лежит файл локализации или прототип, либо пустую строку."""
    return next((part for part in path.lower().split("/")[:-1] if part.startswith("_") and part not in CONTAINERS), "")


def get_entity_path(culture: str, prototype: str) -> str:
    return f"{LOCALE}{culture}/_prototypes/{prototype.lower().removesuffix('.yml')}.ftl"


def get_string_path(path: str, culture: str) -> str:
    parts = [part for part in path.removeprefix(LOCALE).split("/")[1:] if part not in CONTAINERS]
    project = [] if get_project(path) else ["_sunrise"]
    return "/".join([f"{LOCALE}{culture}/_strings", *project, *parts])


def find_added(base: str, pathspecs: list[str], pattern: re.Pattern) -> tuple[dict[str, dict[str, int]], dict[str, set[str]]]:
    """Возвращает по файлам имена, которых там раньше не было, с номерами строк и имена, которые из файла удалены."""
    merge_base = run(["git", "merge-base", base, "HEAD"]).strip()
    # Без --no-renames у перенесённого файла не было бы изменённых строк.
    diff = run([
        "git", "-c", "core.quotePath=false", "diff", "--unified=0", "--no-color", "--no-ext-diff", "--no-renames",
        "--diff-filter=AMD", "--src-prefix=a/", "--dst-prefix=b/", merge_base, "--", *pathspecs,
    ])
    removed = {}
    for section in re.split(r"^diff --git ", diff, flags=re.MULTILINE)[1:]:
        path = re.match(r"a/(.+?) b/\1$", section, re.MULTILINE)[1]
        lines = (line[1:] for line in section.split("\n") if line.startswith("-"))
        removed[path] = {match[1] for line in lines if (match := pattern.match(line))}

    added = {}
    for path, lines in parse_changed_lines(diff).items():
        content = read_lines(REPO_ROOT / path)
        names = {match[1]: line for line in sorted(lines) if (match := pattern.match(content[line - 1]))}
        if names := {name: line for name, line in names.items() if name not in removed[path]}:
            added[path] = names
    return added, removed


def grep(pattern: str, *pathspecs: str, only_matching: bool = False) -> list[str]:
    options = ["-ohE"] if only_matching else ["-E"]
    # Код 1 означает, что ничего не найдено.
    return run(["git", "-c", "core.quotePath=false", "grep", *options, pattern, "--", *pathspecs], (0, 1)).splitlines()


def get_engine_keys() -> set[str]:
    # В дополнительной рабочей копии подмодуль пуст, тогда берём движок из основной.
    main_copy = Path(run(["git", "rev-parse", "--path-format=absolute", "--git-common-dir"]).strip()).parent
    for root in (REPO_ROOT, main_copy):
        if files := list((root / ENGINE_LOCALE).rglob("*.ftl")):
            return {match[1] for file in files for line in read_lines(file) if (match := KEY.match(line))}
    raise RuntimeError("Нет переводов движка. Загрузите его: git submodule update --init RobustToolbox")


def get_locale_keys() -> dict[str, set[str]]:
    """Возвращает ключи каждого языка."""
    keys = defaultdict(set)
    for line in grep("^(\ufeff)?[A-Za-z][A-Za-z0-9_-]* *=", f"{LOCALE}*.ftl"):
        path, _, text = line.partition(":")
        if match := KEY.match(text):
            keys[get_culture(path)].add(match[1])
    if not keys:
        raise RuntimeError(f"Не найдены ключи локализации в {LOCALE}")
    return keys


def get_wizden_keys(wizden: str) -> set[str]:
    # Разница с пустым деревом: в неполной копии CI git докачает нужные файлы одним запросом, а не по одному.
    text = run(["git", "diff", "--no-color", "--no-ext-diff", "--no-renames", EMPTY_TREE, wizden, "--", f"{LOCALE}en-US"])
    return {match[1] for line in text.split("\n") if (match := KEY.match(line[1:]))}


def read_prototypes(path: str) -> list[dict[str, str]]:
    prototypes, indent = [], ""
    for line in read_lines(REPO_ROOT / path):
        if match := PROTOTYPE_START.match(line):
            prototypes.append({})
            indent = " " + match[1]
            line = indent + line[match.end():]
        if prototypes and (match := PROTOTYPE_FIELD.match(line)) and match[1] == indent:
            prototypes[-1][match[2]] = re.split(r"\s#", match[3])[0].strip(" \t\"'")
    return prototypes


def find_entities(ids: set[str]) -> dict[str, str]:
    """Возвращает файлы прототипов сущностей относительно Resources/Prototypes."""
    # Сначала ищем подходящие id через git: читать все прототипы с диска долго.
    files = {
        path for path, _, text in (line.partition(":") for line in grep("^(-| ) *id: ", f"{PROTOTYPES}*.yml"))
        if (match := PROTOTYPE_ID.match(text)) and match[1] in ids
    }
    return {
        prototype["id"]: path.removeprefix(PROTOTYPES)
        for path in files for prototype in read_prototypes(path)
        if prototype.get("type") == "entity" and prototype.get("id") in ids
    }


def create_findings(path: str, lines: dict[str, int], places: dict[tuple[str, str], list[str]]) -> set[Finding]:
    """Собирает имена с одинаковым замечанием в одно, чтобы новый файл не дал сотню сообщений."""
    findings = set()
    for (rule, target), names in places.items():
        keys = ", ".join(f"`{name}`" for name in names[:SHOWN_KEYS])
        if len(names) > SHOWN_KEYS:
            keys += f" и ещё {len(names) - SHOWN_KEYS}"
        findings.add(Finding(path, lines[names[0]], rule, MESSAGES[rule].format(keys=keys, target=target), False))
    return findings


def is_entity_path_allowed(path: str, prototype: str) -> bool:
    if path.lower() == get_entity_path(get_culture(path), prototype).lower():
        return True
    # Переводы для чужих форков, например _Starlight, можно держать в своей папке.
    return get_project(prototype) not in ("", "_sunrise") and "/_prototypes/_sunrise/" in path.lower()


def is_used(key: str, names: set[str]) -> bool:
    parts = key.split("-")
    if len(parts) == 1 or key in names or ENGINE_KEY.match(key):
        return True
    # Код может собирать ключ из начала или конца: $"ui-{id}", $"{id}-name".
    return "-".join(parts[:-1]) in names or any("-".join(parts[:i]) + "-" in names for i in range(1, len(parts)))


def get_used_names() -> set[str]:
    names = grep("[A-Za-z][A-Za-z0-9_]*(-[A-Za-z0-9_]+)*-?", "Content.*/*.cs", "Content.*/*.xaml", f"{PROTOTYPES}*.yml", only_matching=True)
    references = grep(r"\{ *[A-Za-z][A-Za-z0-9_-]*", f"{LOCALE}*.ftl", only_matching=True)
    return {*names, *(reference.lstrip("{ ") for reference in references)}


def check_new_keys(base: str, keys: dict[str, set[str]], engine: set[str], wizden: str | None) -> set[Finding]:
    added, removed = find_added(base, [LOCALE_PATHSPEC], KEY)
    if not added:
        return set()

    entities = find_entities({key[4:] for names in added.values() for key in names if key.startswith("ent-")})
    # Строки апстрима лежат там же, где в апстриме, и переводятся отдельно.
    upstream = engine | (get_wizden_keys(wizden) if wizden else set())
    used, reported = get_used_names(), set()
    # Строка, перенесённая из другого файла, не новая: для неё важно только новое место.
    moved = defaultdict(set)
    for path, names in removed.items():
        moved[get_culture(path)] |= names

    findings = set()
    for path, names in sorted(added.items()):
        culture = get_culture(path)
        places = defaultdict(list)
        for key in names:
            if key.startswith("ent-"):
                if not (prototype := entities.get(key[4:])):
                    places["locale-unknown-entity", ""].append(key)
                elif not is_entity_path_allowed(path, prototype):
                    places["locale-path-mismatch", get_entity_path(culture, prototype)].append(key)
                continue

            if "/_prototypes/" in path:
                places["locale-string-in-prototypes", get_string_path(path, culture)].append(key)
            if key in upstream or key in moved[culture]:
                continue
            if wizden and "/_prototypes/" not in path and not get_project(path):
                places["locale-string-in-vanilla-file", get_string_path(path, culture)].append(key)
            if (other := CULTURES.get(culture)) and key not in keys[other]:
                target = path.replace(culture, other, 1) if get_project(path) else get_string_path(path, other)
                places["locale-one-language", target].append(key)
            if key not in reported and not is_used(key, used):
                places["locale-unused-key", ""].append(key)
                reported.add(key)
        findings |= create_findings(path, names, places)
    return findings


def check_new_entities(base: str, keys: dict[str, set[str]]) -> set[Finding]:
    added, removed = find_added(base, FORK_PROTOTYPES, PROTOTYPE_ID)
    moved = set().union(*removed.values())
    findings = set()
    for path, lines in added.items():
        names = [
            prototype["id"] for prototype in read_prototypes(path)
            if prototype.get("type") == "entity" and prototype.get("id") in lines and prototype["id"] not in moved
            # Без своего имени сущность берёт перевод родителя.
            and prototype.get("name") and prototype.get("abstract") != "true"
            and not HIDDEN_ENTITY.search(f"{path} {prototype['id']} {prototype.get('parent')}")
            and f"ent-{prototype['id']}" not in keys["ru-RU"]
        ]
        if names:
            target = get_entity_path("ru-RU", path.removeprefix(PROTOTYPES))
            findings |= create_findings(path, lines, {("locale-untranslated-entity", target): names})
    return findings


def check_markers(base: str) -> set[Finding]:
    findings = set()
    for path, lines in get_changed_lines(base, [LOCALE_PATHSPEC]).items():
        if get_culture(path) != "ru-RU" and not get_project(path):
            continue
        content = read_lines(REPO_ROOT / path)
        if marked := [line for line in sorted(lines) if MARKER.match(content[line - 1])]:
            message = "Маркеры Sunrise здесь не нужны, удалите их. Свои строки, кроме `ent-…`, кладите в `_strings/_sunrise`."
            findings.add(Finding(path, marked[0], "locale-fork-marker", message, False))
    return findings


def remove_comments(text: str, suffix: str) -> str:
    """Убирает комментарии, сохраняя номера строк."""
    return COMMENT[suffix].sub(lambda match: "\n" * match[0].count("\n") if match[0].startswith(("/", "<")) else match[0], text)


def check_usages(base: str, keys: dict[str, set[str]], engine: set[str]) -> set[Finding]:
    known = engine.union(*keys.values())
    findings = set()
    for path, lines in get_changed_lines(base, FORK_PATHSPECS).items():
        suffix = Path(path).suffix
        if not (pattern := USAGE.get(suffix)):
            continue
        text = remove_comments("\n".join(read_lines(REPO_ROOT / path)), suffix)
        for match in pattern.finditer(text):
            line = text.count("\n", 0, match.start(1)) + 1
            if line in lines and match[1] not in known:
                message = f"Ключа `{match[1]}` нет ни в одном языке, игрок увидит сам ключ."
                findings.add(Finding(path, line, "missing-locale-key", message, True))
    return findings


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base", required=True, help="ревизия, с которой сравнивается рабочая копия")
    parser.add_argument("--wizden", help="ветка master Wizden, без неё строки форка не отличить от строк апстрима")
    parser.add_argument("--strict", action="store_true", help="завершиться с ошибкой, если есть блокирующие замечания")
    args = parser.parse_args()

    keys, engine = get_locale_keys(), get_engine_keys()
    findings = sorted(
        check_usages(args.base, keys, engine) | check_new_keys(args.base, keys, engine, args.wizden)
        | check_new_entities(args.base, keys) | check_markers(args.base)
    )
    if not args.wizden:
        print("Ветка Wizden не указана: строки форка в ванильных файлах не проверены.")
    files = len(get_changed_lines(args.base, [*FORK_PATHSPECS, LOCALE_PATHSPEC]))
    report("Локализация", findings, files, args.strict)
    return int(args.strict and any(item.blocking for item in findings))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
