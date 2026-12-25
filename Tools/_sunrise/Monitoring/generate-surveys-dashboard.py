"""Собирает дашборд опросов Grafana и сверяет метки с сервером."""

import json
import re
from pathlib import Path

OUTPUT = Path(__file__).resolve().with_name("surveys.json")
SERVER = OUTPUT.parents[3] / "Content.Server/_Sunrise/Surveys"
METRIC = "ss14_survey_events_total"
PROMETHEUS = {"type": "prometheus", "uid": "${DS_PROMETHEUS}"}
SOURCES = {
    "post_round": ("После раунда", "#338ced"),
    "ghost": ("Призрак · Tippy", "#d28e05"),
    "button": ("Кнопка", "#00a888"),
}
STEPS = {
    "offered": (
        "Предложения",
        "#338ced",
        "Сервер выдал каталог для кнопки или отправил приглашение. Игрок мог его не увидеть.",
    ),
    "opened": (
        "Открытия",
        "#b877d9",
        "Окно с непустым каталогом открыто хотя бы раз за посещение через этот источник.",
    ),
    "started": (
        "Начатые формы",
        "#d28e05",
        "Первое открытие каждой формы за посещение. Анкета, открытая после раунда автоматически, считается начатой с первого ответа.",
    ),
    "submitted": ("Принятые ответы", "#00a888", "Успешные отправки, подтверждённые API. Ошибки и дубликаты исключены."),
}
RATIOS = {
    "Открытия / предложения": ("opened", "offered", "percentunit"),
    "Ответы / начатые формы": ("submitted", "started", "percentunit"),
    "Ответов на открытие": ("submitted", "opened", "none"),
}
REDUCE = {"calcs": ["lastNotNull"], "fields": "", "values": False}


def check_metric():
    conversion = (SERVER / "SurveySystem.Conversion.cs").read_text(encoding="utf-8")
    submission = (SERVER / "SurveySystem.Submission.cs").read_text(encoding="utf-8")
    if not re.search(rf'CreateCounter\(\s*"{METRIC}"', conversion) or not re.search(
        r'LabelNames\s*=\s*\[\s*"source"\s*,\s*"step"\s*\]', conversion
    ):
        raise SystemExit(f"Проверьте имя и метки {METRIC} в SurveySystem.Conversion.cs")
    sources = set(re.findall(r'(?:SurveySource\.\w+|_)\s*=>\s*"(\w+)"', conversion))
    steps = set(re.findall(r'\bCount\([^,]+,\s*"(\w+)"\)', conversion + submission))
    for label, found, expected in (("source", sources, SOURCES), ("step", steps, STEPS)):
        if found != set(expected):
            raise SystemExit(f"Несовпадение {label} с кодом сервера: {sorted(found ^ set(expected))}")


def events(step=None, source=None, window="$__range"):
    labels = ['job=~"$server"']
    if source:
        labels.append(f'source="{source}"')
    if step:
        labels.append(f'step="{step}"')
    return f"sum(increase({METRIC}{{{','.join(labels)}}}[{window}]))"


def query(step, source, denominator=None):
    # Серия появляется при первом событии. Ноль допустим лишь при наличии данных за период.
    count = f"({events(step, source)} or 0 * {events(source=source)})"
    if not denominator:
        return count
    # Сравнение без bool отбрасывает нулевой знаменатель, сохраняя значение положительного.
    return f"{count} / ({events(denominator, source)} > 0)"


def panel(kind, title, description, series, unit="short"):
    instant = kind != "timeseries"
    targets = []
    overrides = []
    for index, (expr, legend, color) in enumerate(series):
        targets.append(
            {
                "refId": chr(65 + index),
                "datasource": PROMETHEUS,
                "editorMode": "code",
                "expr": expr,
                "legendFormat": legend,
                "instant": instant,
                "range": not instant,
            }
        )
        overrides.append(
            {
                "matcher": {"id": "byName", "options": legend},
                "properties": [{"id": "color", "value": {"mode": "fixed", "fixedColor": color}}],
            }
        )
    defaults = {
        "unit": unit,
        "decimals": {"short": 0, "percentunit": 1, "none": 2}[unit],
        "min": 0,
        "noValue": "—",
        "color": {"mode": "fixed", "fixedColor": series[0][2]},
    }
    if kind == "stat":
        options = {"reduceOptions": REDUCE, "textMode": "value", "colorMode": "value", "graphMode": "none"}
    elif kind == "bargauge":
        options = {
            "reduceOptions": REDUCE,
            "orientation": "horizontal",
            "displayMode": "basic",
            "showUnfilled": False,
            "valueMode": "text",
            "namePlacement": "left",
        }
        if unit == "percentunit":
            defaults["max"] = 1
    else:
        defaults["custom"] = {"drawStyle": "line", "lineWidth": 2, "fillOpacity": 6, "spanNulls": False}
        options = {
            "legend": {"showLegend": True, "displayMode": "list", "placement": "bottom"},
            "tooltip": {"mode": "multi", "sort": "desc"},
        }
    return {
        "type": kind,
        "title": title,
        "description": description,
        "datasource": PROMETHEUS,
        "targets": targets,
        "fieldConfig": {"defaults": defaults, "overrides": overrides},
        "options": options,
    }


def summary(compare):
    def make(title, description, step, color, denominator=None, unit="short"):
        if compare:
            series = [(query(step, key, denominator), name, tint) for key, (name, tint) in SOURCES.items()]
            return panel("bargauge", title, description, series, unit)
        return panel("stat", title, description, [(query(step, None, denominator), title, color)], unit)

    counts = [make(title, description, step, color) for step, (title, color, description) in STEPS.items()]
    ratios = []
    for title, (numerator, denominator, unit) in RATIOS.items():
        description = (
            "За одно открытие можно отправить несколько форм. "
            if unit == "none"
            else "События могут относиться к разным посещениям по обе стороны границы периода. "
        )
        ratios.append(
            make(
                title,
                description + "При нулевом знаменателе значение отсутствует.",
                numerator,
                "#56b4c2",
                denominator,
                unit,
            )
        )
    return counts, ratios


def dashboard():
    panels = []
    y = 0

    def add(items, height):
        nonlocal y
        width = 24 // len(items)
        for index, item in enumerate(items):
            item["id"] = len(panels) + 1
            item["gridPos"] = {"x": index * width, "y": y, "w": width, "h": height}
            panels.append(item)
        y += height

    def row(title):
        add([{"type": "row", "title": title, "collapsed": False, "panels": []}], 1)

    for compare, title in [(False, "События за выбранный период"), (True, "Сравнение источников")]:
        row(title)
        for group in summary(compare):
            add(group, 6 if compare else 4)

    row("Динамика за скользящий час")
    note = "Каждая точка показывает прирост за предыдущие 60 минут. Соседние интервалы перекрываются."
    add(
        [
            panel(
                "timeseries",
                "События по этапам",
                note,
                [(events(step, window="1h"), name, color) for step, (name, color, _) in STEPS.items()],
            ),
            panel(
                "timeseries",
                "Принятые ответы по источникам",
                note,
                [(events("submitted", source, "1h"), name, color) for source, (name, color) in SOURCES.items()],
            ),
        ],
        9,
    )
    return {
        "id": None,
        "uid": "sunrise-surveys",
        "title": "Sunrise · Опросы и голосования",
        "description": "События за выбранный период. Предложения и открытия считаются по посещениям, "
        "начала и ответы — по формам. Prometheus оценивает прирост по собранным отсчётам.",
        "tags": ["sunrise", "surveys"],
        "timezone": "browser",
        "schemaVersion": 39,
        "version": 1,
        "refresh": "1m",
        "time": {"from": "now-24h", "to": "now"},
        "editable": True,
        "graphTooltip": 1,
        "__inputs": [
            {
                "name": "DS_PROMETHEUS",
                "label": "Prometheus игрового сервера",
                "type": "datasource",
                "pluginId": "prometheus",
                "pluginName": "Prometheus",
            }
        ],
        "templating": {
            "list": [
                {
                    "name": "server",
                    "label": "Сервер",
                    "type": "query",
                    "datasource": PROMETHEUS,
                    "query": f"label_values({METRIC}, job)",
                    "refresh": 1,
                    "sort": 1,
                    "multi": True,
                    "includeAll": True,
                    "allValue": ".+",
                    "current": {"text": "All", "value": "$__all"},
                }
            ]
        },
        "panels": panels,
    }


if __name__ == "__main__":
    check_metric()
    board = dashboard()
    OUTPUT.write_text(json.dumps(board, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(f"{board['title']}: {len(SOURCES)} источника, {len(STEPS)} этапа. Файл: {OUTPUT}")
