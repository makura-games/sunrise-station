"""Собирает Grafana-дашборды Рассказчика и метрик станции и сверяет их с метриками в коде."""

import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
OUTPUT = Path(__file__).parent
STATION_CODE = ROOT / "Content.Server/_Sunrise/StationMetrics/StationMetricsSystem.Telemetry.cs"
STORYTELLER_CODE = ROOT / "Content.Server/_Sunrise/Storyteller/Systems/StorytellerSystem.Metrics.cs"

SERVERS = ["spectral", "venus", "perseus"]
# UID старого дашборда: импорт обновит его, а не создаст копию.
STORYTELLER_UID = "bfnqdwycke0w0d"
STATION_UID = "sunrise-station-metrics"

PROMETHEUS = {"type": "prometheus", "uid": "${DS_PROMETHEUS}"}
LOKI = {"type": "loki", "uid": "${DS_LOKI}"}

# Порядок цветов проверен на различимость при дальтонизме, поэтому серии берут их подряд.
SERIES = ["#338ced", "#e76624", "#00a888", "#d28e05", "#e24d8b", "#0aac23", "#9887ef", "#eb6263"]
GOOD, WARNING, SERIOUS, CRITICAL = "#0aac23", "#fbb315", "#f18a59", "#dc3c3d"
MUTED = "#8a8f98"

PACING = {0: ("Затишье", GOOD), 1: ("Нарастание", SERIES[0]), 2: ("Пик", CRITICAL), 3: ("Восстановление", WARNING)}
TYPES = {0: ("Спокойный", GOOD), 1: ("Классический", SERIES[0]), 2: ("Безумный", CRITICAL)}
ALERTS = {
    -1: ("Неизвестно", MUTED),
    0: ("Зелёный", "#0aac23"),
    1: ("Синий", "#338ced"),
    2: ("Фиолетовый", "#9887ef"),
    3: ("Жёлтый", "#fbb315"),
    4: ("Красный", "#dc3c3d"),
    5: ("Гамма", "#e76624"),
    6: ("Дельта", "#8f1d1e"),
    7: ("Эпсилон", "#e0e0e0"),
}
ENGINE = {0: ("Нет", MUTED), 1: ("Удерживается", GOOD), 2: ("На свободе", CRITICAL)}
THREATS = [
    ("Helpful", "Помощь", SERIES[5]),
    ("Neutral", "Нейтральное", MUTED),
    ("MinorCalm", "Малая проблема", SERIES[0]),
    ("MajorCalm", "Крупная проблема", SERIES[6]),
    ("MinorAntag", "Малый антаг", SERIES[3]),
    ("MajorAntag", "Крупный антаг", SERIES[7]),
]

EVENTS = (
    '{App="Robust.Server", Server="$server"} |= "Triggered event:" '
    '| regexp `Triggered event: (?P<event>\\S+) \\(Threat Type: (?P<threat_type>\\w+), Cost: (?P<cost>[0-9.]+)\\)`'
)


def metric(name):
    return f'{name}{{job="$server"}}'


def station(name):
    return metric(f"ss14_station_{name}")


def storyteller(name):
    return metric(f"ss14_storyteller_{name}")


def steps(*pairs):
    return {"mode": "absolute", "steps": [{"color": color, "value": value} for value, color in pairs]}


STRESS_STEPS = steps((None, GOOD), (30, WARNING), (55, CRITICAL))


def value_mappings(values):
    return [{
        "type": "value",
        "options": {str(k): {"index": i, "text": text, "color": color} for i, (k, (text, color)) in enumerate(values.items())},
    }]


def target(expr, legend="", index=0, **extra):
    return {"refId": chr(ord("A") + index), "expr": expr, "legendFormat": legend, "editorMode": "code", "range": True, **extra}


def panel(kind, title, width, height, targets, defaults, options, description="", source=PROMETHEUS, overrides=()):
    return {
        "type": kind,
        "title": title,
        "description": description,
        "datasource": source,
        "gridPos": {"w": width, "h": height},
        "targets": [{**t, "datasource": source} for t in targets],
        "fieldConfig": {"defaults": defaults, "overrides": list(overrides)},
        "options": options,
    }


def fixed_color(name, color):
    return {"matcher": {"id": "byName", "options": name},
            "properties": [{"id": "color", "value": {"mode": "fixed", "fixedColor": color}}]}


REDUCE = {"calcs": ["lastNotNull"], "fields": "", "values": False}


def stat(title, expr, width=4, height=4, description="", thresholds=None, mappings=None, unit="short", decimals=0):
    return panel(
        "stat", title, width, height, [target(expr)],
        {"color": {"mode": "thresholds"}, "thresholds": thresholds or steps((None, "text")),
         "mappings": value_mappings(mappings) if mappings else [], "unit": unit, "decimals": decimals},
        {"colorMode": "value", "graphMode": "none", "justifyMode": "auto", "orientation": "auto",
         "textMode": "value", "reduceOptions": REDUCE},
        description)


def gauge(title, expr, width=4, height=6, description="", thresholds=None):
    return panel(
        "gauge", title, width, height, [target(expr)],
        {"color": {"mode": "thresholds"}, "thresholds": thresholds or steps((None, SERIES[0])),
         "min": 0, "max": 100, "unit": "short", "decimals": 0},
        {"orientation": "auto", "reduceOptions": REDUCE, "showThresholdLabels": False, "showThresholdMarkers": bool(thresholds)},
        description)


def lines(title, series, width=12, height=8, description="", unit="short", stacked=False, thresholds=None,
          minimum=0, maximum=None, bars=False, source=PROMETHEUS):
    """series: (запрос, подпись) или (запрос, подпись, цвет)."""
    series = [(s[0], s[1], s[2] if len(s) > 2 else SERIES[i]) for i, s in enumerate(series)]
    custom = {
        "drawStyle": "bars" if bars else "line",
        "lineInterpolation": "linear",
        "lineWidth": 1 if stacked or bars else 2,
        "fillOpacity": 70 if stacked or bars else 0,
        "gradientMode": "none",
        "showPoints": "never",
        "spanNulls": False,
        "axisSoftMin": 0,
        "stacking": {"mode": "normal" if stacked or bars else "none", "group": "A"},
        "thresholdsStyle": {"mode": "dashed" if thresholds else "off"},
    }
    defaults = {"color": {"mode": "fixed", "fixedColor": SERIES[0]}, "custom": custom, "unit": unit,
                "min": minimum, "thresholds": thresholds or steps((None, "text"))}
    if maximum is not None:
        defaults["max"] = maximum
    options = {
        "legend": {"showLegend": len(series) > 1, "displayMode": "list", "placement": "bottom", "calcs": ["lastNotNull"]},
        "tooltip": {"mode": "multi", "sort": "none" if stacked else "desc"},
    }
    return panel("timeseries", title, width, height, [target(e, name, i) for i, (e, name, _) in enumerate(series)],
                 defaults, options, description, source, [fixed_color(name, color) for _, name, color in series])


def timeline(title, series, mappings, width=24, height=4, description=""):
    return panel(
        "state-timeline", title, width, height, [target(e, name, i) for i, (e, name) in enumerate(series)],
        # В режиме thresholds Grafana склеивает соседние состояния одного порога и теряет подписи.
        {"color": {"mode": "fixed", "fixedColor": MUTED}, "thresholds": steps((None, MUTED)), "mappings": value_mappings(mappings),
         "custom": {"fillOpacity": 85, "lineWidth": 0, "spanNulls": False, "insertNulls": False}},
        {"mergeValues": True, "showValue": "auto", "alignValue": "left", "rowHeight": 0.8,
         "legend": {"showLegend": True, "displayMode": "list", "placement": "bottom"}, "tooltip": {"mode": "single"}},
        description)


def ranking(title, query, width=12, height=10, description="", source=PROMETHEUS, extra=None):
    return panel(
        "bargauge", title, width, height, [query],
        {"color": {"mode": "fixed", "fixedColor": SERIES[0]}, "thresholds": steps((None, SERIES[0])),
         "min": 0, "unit": "short", "decimals": 0},
        {"orientation": "horizontal", "displayMode": "basic", "showUnfilled": False, "valueMode": "text",
         "namePlacement": "auto", "sizing": "auto", "minVizHeight": 14, "maxVizHeight": 28, "reduceOptions": REDUCE},
        description, source)


def row(title, panels, collapsed=False):
    return {"title": title, "panels": panels, "collapsed": collapsed}


def threat_overrides():
    return [{"matcher": {"id": "byName", "options": key},
             "properties": [{"id": "displayName", "value": text},
                            {"id": "color", "value": {"mode": "fixed", "fixedColor": color}}]}
            for key, text, color in THREATS]


def events_chart():
    result = lines("События по типу угрозы", [("", "")], 24, 8, "Число событий, запущенных Рассказчиком за интервал графика.",
                   bars=True, source=LOKI)
    result["targets"] = [{**target(f"sum by (threat_type) (count_over_time({EVENTS} [$__interval]))", "{{threat_type}}"),
                          "queryType": "range", "datasource": LOKI}]
    result["interval"] = "5m"
    result["fieldConfig"]["defaults"]["decimals"] = 0
    result["fieldConfig"]["overrides"] = threat_overrides()
    result["options"]["legend"] = {"showLegend": True, "displayMode": "list", "placement": "bottom", "calcs": ["sum"]}
    return result


def events_table():
    query = EVENTS + ' | line_format `{"event": "{{.event}}", "threat_type": "{{.threat_type}}", "cost": {{.cost}}}`'
    result = panel(
        "table", "Журнал событий", 14, 12, [{**target(query), "queryType": "range", "maxLines": 1000}],
        {"color": {"mode": "fixed", "fixedColor": "text"}, "custom": {"align": "auto", "cellOptions": {"type": "auto"}}},
        {"showHeader": True, "cellHeight": "sm", "footer": {"show": False}, "sortBy": [{"displayName": "Время", "desc": True}]},
        "Последние 1000 запущенных событий за выбранный период.", LOKI,
        [{"matcher": {"id": "byName", "options": "Тип угрозы"},
          "properties": [{"id": "mappings", "value": [{"type": "value", "options": {
              key: {"index": i, "text": text, "color": color} for i, (key, text, color) in enumerate(THREATS)}}]},
              {"id": "custom.cellOptions", "value": {"type": "color-text"}}]},
         {"matcher": {"id": "byName", "options": "Цена"}, "properties": [{"id": "custom.width", "value": 90}]}])
    result["transformations"] = [
        {"id": "extractFields", "options": {"source": "Line", "format": "json", "replace": False}},
        {"id": "filterFieldsByName", "options": {"include": {"names": ["Time", "event", "threat_type", "cost"]}}},
        {"id": "organize", "options": {
            "indexByName": {"Time": 0, "event": 1, "threat_type": 2, "cost": 3},
            "renameByName": {"Time": "Время", "event": "Событие", "threat_type": "Тип угрозы", "cost": "Цена"}}},
    ]
    return result


def top_events():
    query = {**target(f"topk(15, sum by (event) (count_over_time({EVENTS} [$__range])))", "{{event}}"),
             "queryType": "instant", "range": False, "instant": True}
    result = ranking("Самые частые события", query, 10, 12, "Повторы за выбранный период, первые 15.", LOKI)
    # Loki отдаёт все события одной таблицей, поэтому каждая её строка выводится отдельной полосой.
    result["options"]["reduceOptions"] = {"calcs": [], "fields": "/^Value/", "values": True, "limit": 15}
    result["transformations"] = [{"id": "sortBy", "options": {"sort": [{"field": "Value #A", "desc": True}]}}]
    return result


def storyteller_rows():
    # Множители потолка бюджета из storyteller_types.yml: Calm 0.5, Classic 1.0, Insane 1.5.
    ceiling = f"{storyteller('max_threat_budget')} * (0.5 + 0.5 * {storyteller('type')})"
    return [
        row("Сейчас", [
            stat("Рассказчик", storyteller("type"), 6, 3, mappings=TYPES),
            stat("Фаза", storyteller("pacing_state"), 6, 3, mappings=PACING),
            stat("Бюджет", storyteller("threat_budget"), 6, 3, "Общий бюджет на обычные события."),
            stat("Крупный бюджет", storyteller("major_threat_budget"), 6, 3, "Отдельный бюджет на крупных антагов."),
        ]),
        row("История", [
            timeline("Фазы", [(storyteller("pacing_state"), "Фаза")], PACING),
            timeline("Тип Рассказчика", [(storyteller("type"), "Тип")], TYPES),
        ]),
        row("На что опирается Рассказчик", [
            lines("Стресс экипажа", [(storyteller("crew_stress"), "Стресс")], maximum=100, thresholds=STRESS_STEPS,
                  description="До 30 бюджет копится полностью, от 30 вдвое медленнее, от 55 начинается восстановление. "
                              "Из чего складывается стресс, видно на дашборде метрик станции."),
            lines("Сила станции", [(storyteller("station_strength"), "Сила")], maximum=100,
                  description="Считается с масштабами текущего типа Рассказчика, поэтому в «Спокойном» и «Безумном» "
                              "может отличаться от силы на дашборде метрик станции."),
            lines("Бюджеты угроз", [(storyteller("threat_budget"), "Общий"), (storyteller("major_threat_budget"), "Крупный"),
                                    (ceiling, "Потолок", MUTED)], 24,
                  description="Потолок учитывает множитель типа Рассказчика из storyteller_types.yml."),
        ]),
        row("События", [events_chart(), top_events(), events_table()]),
    ]


def station_rows():
    def engine(name):
        return f"{station(name + '_active')} * (2 - {station(name + '_contained')})"

    def share(value, total):
        return f"{station(value)} / ({station(total)} > 0)"

    zero_good = steps((None, GOOD), (1, CRITICAL))
    distribution = {**target(f"sort_desc({station('crew_distribution')} > 0)", "{{department}}"), "range": False, "instant": True}
    return [
        row("Сейчас", [
            stat("Код тревоги", station("alert_level"), mappings=ALERTS),
            stat("Живые игроки", station("alive_players"), 3),
            stat("Мёртвые", station("dead_players"), 3),
            stat("Антагонисты", station("active_antagonist_count"), 3),
            stat("Стресс", station("crew_stress"), 3, thresholds=STRESS_STEPS),
            stat("Сила", station("strength"), 3),
            stat("Прорыв удержания", station("containment_breach"), 5, thresholds=zero_good,
                 mappings={0: ("Нет", GOOD), 1: ("Прорыв", CRITICAL)}, description="Сингулярность или тесла на свободе."),
            timeline("История кодов", [(station("alert_level"), "Код")], ALERTS),
        ]),
        row("Стресс экипажа", [
            lines("Из чего складывается стресс", [
                (station("stress_dead"), "Потери"), (station("stress_atmosphere"), "Атмосфера"), (station("stress_power"), "Питание"),
                (station("stress_loud_antagonist"), "Громкие антаги"), (station("stress_containment"), "Прорыв удержания"),
                (station("stress_damage"), "Ранения"),
            ], stacked=True, description="Только факторы, которые входят в стресс."),
            lines("Новая и старая формула", [(station("crew_stress"), "Новая"), (station("legacy_crew_stress"), "Старая", MUTED)],
                  maximum=100, thresholds=STRESS_STEPS, description="Пунктир: пороги Рассказчика 30 и 55."),
            lines("Факторы вне стресса", [
                (station("stress_antagonist"), "Антагонисты"), (station("stress_alert_level"), "Код тревоги"),
                (station("stress_anomaly"), "Аномалии и артефакты"), (station("stress_mess"), "Грязь"),
                (station("stress_ghost"), "Призраки"), (station("stress_economy"), "Экономика"), (station("stress_ert"), "Спецотряды"),
            ], 24, description="Входили в старую формулу. Сейчас собираются только для наблюдения и на Рассказчика не влияют."),
        ]),
        row("Сила станции", [
            lines("Из чего складывается сила", [
                (station("strength_security"), "Служба безопасности"), (station("strength_armed_crew"), "Вооружённый экипаж"),
                (station("strength_mechs"), "Мехи"), (station("strength_silicons"), "Синтетики"),
                (station("strength_technology"), "Технологии"),
            ], stacked=True),
            lines("Новая и старая формула", [(station("strength"), "Новая"), (station("legacy_strength"), "Старая", MUTED)], maximum=100),
        ]),
        row("Экипаж", [
            lines("Игроки", [
                (station("total_players"), "Всего в игре"), (station("alive_players"), "Живые"), (station("dead_players"), "Мёртвые"),
                (station("ghost_players"), "Призраки живых тел"), (station("alive_crew"), "Живой экипаж без СБ и антагов"),
            ]),
            lines("Потери экипажа", [
                (share("dead_command_count", "roster_command_count"), "Командование"), (share("dead_crew_count", "roster_crew_count"), "Остальные"),
            ], unit="percentunit", maximum=1, description="Доля погибших от штатного состава."),
            lines("Штатный состав", [
                (station("crew_roster_count"), "Всего"), (station("roster_command_count"), "Командование"), (station("roster_crew_count"), "Остальные"),
                (station("dead_command_count"), "Погибшее командование"), (station("dead_crew_count"), "Погибшие остальные"),
            ]),
            ranking("Живой экипаж по отделам", distribution, 12, 8),
            lines("Приток и отток игроков", [(station("player_join_rate"), "Вошли"), (station("player_leave_rate"), "Вышли")],
                  8, description="За последние 10 минут."),
            lines("Средний урон экипажа", [(station("average_crew_damage"), "Урон")], 8),
            lines("Доступные роли призраков", [(station("available_ghost_roles"), "Роли")], 8),
        ]),
        row("Боевые силы", [
            lines("СБ, оружие и антагонисты", [
                (station("security_count"), "Служба безопасности"), (station("crew_weapon_count"), "Экипаж с оружием"),
                (station("active_antagonist_count"), "Антагонисты (всего)"),
                (station("loud_antagonist_count"), "Громкие антаги"),
                (station("silent_antagonist_count"), "Скрытые антаги"),
            ]),
            lines("Спецотряды", [
                (station("active_ert_count"), "Всего"), (station("active_ert_helpful_count"), "ОБР"),
                (station("active_cburn_count"), "РХБЗЗ"), (station("active_death_squad_count"), "Эскадрон смерти"),
            ], description="На Рассказчика не влияют."),
            lines("Мехи", [
                (station("combat_mech_count"), "Боевые"), (station("utility_mech_count"), "Рабочие"), (station("hostile_mech_count"), "Под управлением антагов"),
            ]),
            lines("Синтетики", [
                (station("loyal_borg_count"), "Лояльные борги"), (station("loyal_ai_count"), "Лояльные ИИ"),
                (station("hostile_silicon_count"), "Враждебные / эмагнутые"),
            ]),
            lines("Сырые боевые оценки", [
                (station("armed_crew_score"), "Вооружённый экипаж"), (station("mech_combat_score"), "Мехи"),
                (station("silicon_combat_score"), "Синтетики"),
                (station("antagonist_stress_score"), "Антагонисты (всего)"),
                (station("loud_antagonist_stress_score"), "Громкие антаги"),
                (station("silent_antagonist_stress_score"), "Скрытые антаги"),
            ], 24, description="До сглаживания и приведения к баллам силы и стресса."),
        ]),
        row("Экономика и наука", [
            lines("Карго", [(station("cargo_balance"), "Баланс"), (station("cargo_spent"), "Потрачено за раунд")]),
            lines("Очки исследований", [(station("science_points"), "Очки")]),
            lines("Прогресс исследований", [
                (share("research_score", "max_research_score"), "С учётом веса"), (share("unlocked_technology_count", "total_technology_count"), "По числу технологий"),
            ], unit="percentunit", maximum=1),
            lines("Оценка материалов", [(station("material_strength_score"), "Оценка")]),
            lines("Вклад карго и материалов в старую силу", [
                (station("strength_cargo"), "Карго"), (station("strength_materials"), "Материалы"),
            ], 24, 6, "В новую силу станции баланс карго и запасы материалов не входят."),
        ]),
        row("Состояние станции", [
            lines("Атмосфера и питание", [
                (station("atmos_unsafe_ratio"), "Опасная атмосфера"), (station("power_deficit_ratio"), "Разряженные ЛКП"),
            ], unit="percentunit", maximum=1, description="Доля датчиков атмосферы в опасном состоянии и доля разряженных ЛКП."),
            timeline("Сингулярность и тесла", [(engine("singularity"), "Сингулярность"), (engine("tesla"), "Тесла")], ENGINE, 12, 8),
            lines("Аномалии и артефакты", [(station("anomalies_count"), "Аномалии"), (station("active_artifacts_count"), "Активные артефакты")]),
            lines("Грязь", [(station("puddles_count"), "Лужи"), (station("footprints_count"), "Следы"), (station("trash_count"), "Мусор")]),
            stat("Размер станции", station("total_tiles"), 24, 3, "Число датчиков атмосферы, по которому оценивается размер станции."),
        ]),
    ]


def layout(rows):
    result, y, next_id = [], 0, 1
    for section in rows:
        result.append({"id": next_id, "type": "row", "title": section["title"], "collapsed": False, "panels": [],
                       "gridPos": {"x": 0, "y": y, "w": 24, "h": 1}})
        next_id += 1
        y += 1
        x = line_height = 0
        for item in section["panels"]:
            size = item["gridPos"]
            if x + size["w"] > 24:
                y += line_height
                x = line_height = 0
            item["gridPos"] = {"x": x, "y": y, **size}
            item["id"] = next_id
            next_id += 1
            x += size["w"]
            line_height = max(line_height, size["h"])
            result.append(item)
        y += line_height
    return result


def dashboard(uid, title, description, rows, linked, with_loki):
    inputs = [("DS_PROMETHEUS", "Prometheus", "prometheus")] + ([("DS_LOKI", "Loki", "loki")] if with_loki else [])
    return {
        "id": None,
        "uid": uid,
        "title": title,
        "description": description,
        "tags": ["sunrise", "station"],
        "timezone": "browser",
        "schemaVersion": 39,
        "version": 1,
        "refresh": "1m",
        "time": {"from": "now-6h", "to": "now"},
        "editable": True,
        "graphTooltip": 1,
        "__inputs": [{"name": name, "label": label, "description": "Выбирается один раз при импорте.", "type": "datasource",
                      "pluginId": plugin, "pluginName": label} for name, label, plugin in inputs],
        "templating": {"list": [{
            "name": "server", "label": "Сервер", "type": "custom", "query": ",".join(SERVERS),
            "current": {"selected": True, "text": SERVERS[0], "value": SERVERS[0]},
            "options": [{"selected": s == SERVERS[0], "text": s, "value": s} for s in SERVERS],
            "multi": False, "includeAll": False, "hide": 0,
        }]},
        "annotations": {"list": []},
        "links": [{"type": "link", "title": linked[1], "url": f"/d/{linked[0]}", "icon": "dashboard",
                   "includeVars": True, "keepTime": True, "targetBlank": False}],
        "panels": layout(rows),
    }


def check_coverage(boards):
    """Каждая метрика из кода должна быть на своём дашборде, и каждая метрика дашборда должна быть в коде."""
    station_code = STATION_CODE.read_text(encoding="utf-8")
    storyteller_code = STORYTELLER_CODE.read_text(encoding="utf-8")
    exported = {
        "ss14_station_": {f"ss14_station_{n}" for n in re.findall(r'new\("(\w+)",', station_code)}
                         | set(re.findall(r'"(ss14_station_\w+)"', station_code)),
        # Счётчик событий не выводится: журнал Loki даёт те же события точнее и со временем.
        "ss14_storyteller_": set(re.findall(r'"(ss14_storyteller_\w+)"', storyteller_code)) - {"ss14_storyteller_events_triggered_total"},
    }
    for prefix, board in boards.items():
        used = set(re.findall(r"ss14_\w+", json.dumps(board["panels"])))
        if used != exported[prefix]:
            raise SystemExit(f"{board['title']}: нет на дашборде {sorted(exported[prefix] - used)}, "
                             f"нет в коде {sorted(used - exported[prefix])}")
        print(f"{board['title']}: {len(used)} метрик, {sum(p['type'] != 'row' for p in board['panels'])} панелей")


def main():
    story_title, station_title = "Sunrise · Рассказчик", "Sunrise · Метрики станции"
    story = dashboard(STORYTELLER_UID, story_title, "Состояние, бюджеты и события Рассказчика.",
                      storyteller_rows(), (STATION_UID, station_title), True)
    stations = dashboard(STATION_UID, station_title, "Все показатели станции. Собираются в любом режиме, в том числе без Рассказчика.",
                         station_rows(), (STORYTELLER_UID, story_title), False)
    check_coverage({"ss14_storyteller_": story, "ss14_station_": stations})
    for name, board in (("storyteller.json", story), ("station-metrics.json", stations)):
        with open(OUTPUT / name, "w", encoding="utf-8", newline="\n") as file:
            json.dump(board, file, ensure_ascii=False, indent=2)
            file.write("\n")


if __name__ == "__main__":
    main()
