"""Собирает Grafana-дашборд производительности сервера и сверяет его с метриками в коде."""

import importlib.util
import json
import re
from pathlib import Path

OUTPUT = Path(__file__).resolve().with_name("performance.json")
ROOT = OUTPUT.parents[3]

spec = importlib.util.spec_from_file_location("station_dashboards", OUTPUT.with_name("generate-station-dashboards.py"))
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
PROMETHEUS, SERIES, MUTED = base.PROMETHEUS, base.SERIES, base.MUTED
GOOD, WARNING, CRITICAL = base.GOOD, base.WARNING, base.CRITICAL
lines, panel, stat, steps, row, target = base.lines, base.panel, base.stat, base.steps, base.row, base.target

# Файлы, где объявлены метрики. Метрики .NET приходят из библиотек, их имена сняты с работающего сервера.
SOURCES = [
    "RobustToolbox/Robust.Server/BaseServer.cs",
    "RobustToolbox/Robust.Server/GameObjects/ServerEntityManager.cs",
    "RobustToolbox/Robust.Server/GameStates/PvsSystem.cs",
    "RobustToolbox/Robust.Server/Player/PlayerManager.cs",
    "RobustToolbox/Robust.Shared/GameObjects/EntitySystemManager.cs",
    "RobustToolbox/Robust.Shared/Network/NetManager.cs",
    "RobustToolbox/Robust.Shared/Network/Transfer/BaseTransferManager.cs",
    "RobustToolbox/Robust.Shared/Physics/Systems/SharedPhysicsSystem.cs",
    "RobustToolbox/Robust.Shared/Timing/GameLoop.cs",
    "Content.Server/Administration/Logs/AdminLogManager.cs",
    "Content.Server/Database/ServerDbManager.cs",
    "Content.Server/GameTicking/GameTicker.RoundFlow.cs",
    "Content.Server/NPC/Systems/NPCSteeringSystem.cs",
    "Content.Server/NPC/Systems/NPCSystem.cs",
    "Content.Server/Physics/Controllers/MoverController.cs",
    "Content.Server/_Sunrise/PrometheusMetrics/ServerLoadMetricsSystem.cs",
    "Content.Server/_Sunrise/TTS/TTSManager.cs",
]
RUNTIME = {
    "dotnet_contention_total", "dotnet_gc_allocated_bytes_total", "dotnet_gc_collection_count_total", "dotnet_gc_heap_size_bytes",
    "dotnet_exceptions_total", "dotnet_threadpool_num_threads", "dotnet_total_memory_bytes", "process_cpu_seconds_total",
    "process_num_threads", "process_start_time_seconds", "process_working_set_bytes", "robust_resizablememoryregion_used_bytes",
    "system_runtime_dotnet_exceptions", "system_runtime_dotnet_gc_last_collection_heap_fragmentation_size",
    "system_runtime_dotnet_gc_last_collection_memory_committed_size", "system_runtime_dotnet_gc_pause_time",
    "system_runtime_dotnet_thread_pool_queue_length",
}

TICK = "robust_game_loop_frametime"
AREA = "robust_server_update_usage"
SYSTEM = "robust_entity_systems_update_usage"
STATE = "robust_game_state_update_usage"
BEFORE = "robust_entity_physics_controller_before_solve"
AFTER = "robust_entity_physics_controller_after_solve"
# Последняя граница гистограммы тика. Точнее измерить более долгие тики нельзя.
TICK_LIMIT = "0.038443359375"
ONE = 'job="$server"'
ALL = 'job=~"$servers"'

LOAD_STEPS = steps((None, GOOD), (0.7, WARNING), (0.9, CRITICAL))


def selector(name, labels="", job=ONE):
    return f"{name}{{{job}{',' if labels else ''}{labels}}}"


def rate(name, labels="", window="$__rate_interval", job=ONE, shift="", func="rate"):
    return f"{func}({selector(name, labels, job)}[{window}]{shift})"


def per_tick(name, labels="", by="job", **kwargs):
    """Среднее время на один тик. Одинаково честно для систем, которые работают каждый тик и раз в секунду."""
    ticks = rate(f"{TICK}_count", **kwargs)
    return f"sum by ({by}) ({rate(name + '_sum', labels, **kwargs)}) / on () group_left () sum({ticks})"


def per_tick_by_job(name, labels="", **kwargs):
    ticks = rate(f"{TICK}_count", **kwargs)
    return f"sum by (job) ({rate(name + '_sum', labels, **kwargs)}) / sum by (job) ({ticks})"


def quantile(q, name, by="", window="$__rate_interval"):
    return f"histogram_quantile({q}, sum by (le{', ' + by if by else ''}) ({rate(name + '_bucket', window=window)}))"


def per_player(expr, job=ONE, shift=""):
    return f"{expr} / (sum by (job) ({selector('robust_player_count', job=job)}{shift}) >= 5)"


def top(count, expr, ranking, by):
    """Один и тот же состав серий на всём графике: лидеры выбираются по всему периоду, а не в каждой точке."""
    return f"{expr} and on ({by}) topk({count}, {ranking})"


def dynamic(title, series, *args, **kwargs):
    """График, где подписи серий приходят из меток."""
    result = lines(title, series, *args, **kwargs)
    result["fieldConfig"]["overrides"] = []
    result["fieldConfig"]["defaults"]["color"] = {"mode": "palette-classic"}
    result["options"]["legend"] = {"showLegend": True, "displayMode": "table", "placement": "right", "calcs": ["mean", "max"],
                                   "sortBy": "Mean", "sortDesc": True}
    return result


def ranking(title, expr, legend, width=12, height=10, description="", color=SERIES[0], unit="s"):
    result = base.ranking(title, {**target(expr, legend), "instant": True, "range": False}, width, height, description)
    result["fieldConfig"]["defaults"].update(unit=unit, decimals=2, color={"mode": "fixed", "fixedColor": color},
                                             thresholds=steps((None, color)), noValue="Нет данных")
    # Мгновенный запрос не хранит порядок topk, поэтому сортируем здесь.
    result["transformations"] = [
        {"id": "reduce", "options": {"reducers": ["lastNotNull"]}},
        {"id": "sortBy", "options": {"sort": [{"field": "Last *", "desc": True}]}},
    ]
    result["options"]["reduceOptions"] = {"calcs": [], "fields": "", "values": True, "limit": 25}
    result["options"]["text"] = {"titleSize": 13, "valueSize": 14}
    return result


def heatmap(title, description):
    result = panel("heatmap", title, 12, 8, [{**target(f"sum by (le) ({rate(TICK + '_bucket', func='increase')})", "{{le}}"), "format": "heatmap"}],
                   {"custom": {"hideFrom": {"legend": False, "tooltip": False, "viz": False}, "scaleDistribution": {"type": "linear"}}},
                   {"calculate": False, "cellGap": 1, "color": {"mode": "scheme", "scheme": "Turbo", "steps": 64, "exponent": 0.5, "scale": "exponential", "fill": "dark-orange"},
                    "yAxis": {"unit": "s", "axisPlacement": "left"}, "rowsFrame": {"layout": "auto"}, "legend": {"show": False},
                    "tooltip": {"mode": "single", "yHistogram": False}, "filterValues": {"le": 1e-9}}, description)
    return result


def overview():
    pause = rate("system_runtime_dotnet_gc_pause_time", window="5m")
    return row("Сейчас", [
        stat("Загрузка главного потока", rate(f"{TICK}_sum", window="5m"), 4, 4,
             "Сколько времени тики занимают от реального, среднее за 5 минут. При 100 % сервер перестаёт успевать.", LOAD_STEPS, unit="percentunit", decimals=1),
        stat("Тикрейт", rate("robust_server_curtick", window="1m"), 3, 4, "Тиков в секунду за последнюю минуту.", unit="none", decimals=1),
        stat("Тик, p99", quantile(0.99, TICK, window="5m"), 3, 4,
             "Каждый сотый тик дольше этого. Больше 38 мс гистограмма движка не различает.", unit="s", decimals=1),
        stat("Игроки", selector("robust_player_count"), 2),
        stat("Сущности", selector("robust_entities_count"), 3),
        stat("Память", selector("process_working_set_bytes"), 3, unit="bytes", decimals=1),
        stat("Паузы GC", pause, 3, 4, "Доля времени, когда сборщик мусора останавливал сервер, за 5 минут.",
             steps((None, GOOD), (0.02, WARNING), (0.05, CRITICAL)), unit="percentunit", decimals=1),
        stat("Без перезапуска", selector("robust_server_uptime"), 3, unit="dtdurations"),
    ])


def tick_rows():
    fast = rate(TICK + "_bucket", f'le="{TICK_LIMIT}"')
    share = f"sum({fast}) / sum({rate(TICK + '_count')})"
    known = per_tick(AREA, 'area=~"EntitySystems|GameState|EntityNet|QueuedDeletion"')
    return row("Тик", [
        lines("Загрузка главного потока", [(rate(f"{TICK}_sum"), "Загрузка")], unit="percentunit", thresholds=LOAD_STEPS,
              description="Доля реального времени, занятая тиками. Не зависит от настроенного тикрейта, поэтому это главный показатель запаса."),
        lines("Длительность тика", [(f"{rate(TICK + '_sum')} / {rate(TICK + '_count')}", "Среднее"),
                                    (quantile(0.95, TICK), "p95"), (quantile(0.99, TICK), "p99")], unit="s",
              description="Гистограмма движка заканчивается на 38 мс, поэтому p95 и p99 выше не поднимаются. Среднее точное."),
        heatmap("Распределение длительности тиков", "Чем ярче ячейка, тем больше тиков такой длительности. Верхняя строка: дольше 38 мс."),
        lines("Тики дольше 38 мс", [(f"clamp_min(1 - {share}, 0)", "Доля", SERIES[7])], unit="percentunit",
              description="Игроки замечают именно такие тики. Среднее их скрывает."),
        lines("Из чего состоит тик", [
            (per_tick(AREA, 'area="EntitySystems"'), "Игровые системы"), (per_tick(AREA, 'area="GameState"'), "Рассылка состояний (GameState)"),
            (per_tick(AREA, 'area="EntityNet"'), "Сообщения игроков"), (per_tick(AREA, 'area="QueuedDeletion"'), "Удаление сущностей"),
            (f"clamp_min({per_tick(TICK)} - on (job) {known}, 0)", "Остальное", MUTED),
        ], unit="s", stacked=True, description="Среднее время на тик."),
        lines("Тикрейт", [(rate("robust_server_curtick"), "Тиков в секунду")], description="Просадка означает, что сервер не успевает и игра замедляется."),
    ])


def system_rows():
    order = f"sum by (system) ({rate(SYSTEM + '_sum', window='$__range', shift=' @ end()')})"
    systems = per_tick(SYSTEM, by="system")
    controllers = (f"(sum by (controller) ({rate(BEFORE + '_sum')}) + sum by (controller) ({rate(AFTER + '_sum')}))"
                   f" / on () group_left () sum({rate(TICK + '_count')})")
    tail = f"sum({systems}) - sum({top(10, systems, order, 'system')})"
    return row("Игровые системы", [
        dynamic("Самые дорогие системы", [(top(10, systems, order, "system"), "{{system}}"), (tail, "Все остальные")], 24, 11,
                "Среднее время на тик. Десять лидеров выбраны по всему периоду графика.", unit="s", stacked=True),
        ranking("В среднем за период", f"topk(20, {per_tick(SYSTEM, by='system', window='$__range')})", "{{system}}", 12, 15,
                "Среднее время на тик за выбранный период. Показывает, что даёт постоянную нагрузку."),
        ranking("Самые долгие вызовы, p99", f"topk(20, {quantile(0.99, SYSTEM, 'system', '$__range')})", "{{system}}", 12, 15,
                "Каждый сотый вызов дольше этого. Показывает, что вызывает рывки. Больше 16,8 мс гистограмма не различает.", SERIES[1]),
        dynamic("Контроллеры физики", [(controllers, "{{controller}}")], 12, 8,
                "Входят во время PhysicsSystem. Среднее время на тик.", unit="s"),
        lines("Что нагружает системы", [(selector("robust_entities_count") + " / 1000", "Сущности, тысяч"), (selector("npc_active_count"), "Активные NPC"),
              (selector("npc_steering_active_count"), "Идущие NPC"), (selector("physics_active_mover_count"), "Активные передвижения")]),
        lines("Нагрузка физики", [(selector("physics_awake_body_count"), "Неспящие тела"),
              (selector("physics_awake_body_contact_count"), "Контакты неспящих тел")],
              description="Замер раз в 5 секунд. Контакт двух неспящих тел учитывается дважды."),
        lines("Нагрузка атмосферы", [(selector("atmos_active_tile_count"), "Активные тайлы"), (selector("atmos_hotspot_tile_count"), "Горящие тайлы"),
              (selector("atmos_excited_group_count"), "Группы тайлов")], description="Замер раз в 5 секунд, сумма по всем гридам."),
    ])


def state_rows():
    state_buckets = rate(AREA + "_bucket", 'area="GameState"')
    regions = selector("robust_resizablememoryregion_used_bytes")
    return row("Рассылка состояний (PVS)", [
        dynamic("Этапы GameState", [(per_tick(STATE, by="area"), "{{area}}")], 12, 9, "Среднее время на тик.", unit="s", stacked=True),
        lines("Время GameState", [(per_tick(AREA, 'area="GameState"'), "Среднее на тик"),
              (f"histogram_quantile(0.99, sum by (le) ({state_buckets}))", "p99")], 12, 9, unit="s"),
        lines("GameState на игрока", [(per_player(per_tick(AREA, 'area="GameState"')), "На тик")], unit="s",
              description="Помогает сравнивать раунды с разным онлайном. Считается от 5 игроков."),
        dynamic("Память PVS", [(f'label_replace({regions}, "kind", "$1", "type", ".*[.](.+)")', "{{kind}}")], 12, 8, unit="bytes"),
    ])


def network_rows():
    sent = rate("robust_net_sent_messages")
    return row("Сеть", [
        lines("Трафик", [(rate("robust_net_sent_bytes"), "Отправлено"), (rate("robust_net_recv_bytes"), "Получено"),
                         (rate("robust_transfer_sent_bytes"), "Отправка файлов")], unit="Bps",
              description="Отправка файлов идёт через отдельную систему и в основной трафик может не входить."),
        lines("Трафик на игрока", [(per_player(f"sum by (job) ({rate('robust_net_sent_bytes')})"), "Отправлено")], unit="Bps",
              description="Считается от 5 игроков."),
        lines("Пакеты и сообщения", [(rate("robust_net_sent_packets"), "Пакеты отправлены"), (sent, "Сообщения отправлены"),
              (rate("robust_net_recv_packets"), "Пакеты получены"), (rate("robust_net_recv_messages"), "Сообщения получены")], unit="cps"),
        lines("Повторная отправка", [(f"{rate('robust_net_resent_delay')} / ({sent} > 0)", "Нет подтверждения вовремя"),
              (f"{rate('robust_net_resent_hole')} / ({sent} > 0)", "Пропуск в последовательности")], unit="percentunit",
              description="Доля от всех отправленных сообщений. Рост означает потери в сети или перегрузку сервера."),
        lines("Отброшенные входящие", [(rate("robust_net_dropped"), "Сообщений в секунду", SERIES[7])], 24, 6, unit="cps"),
    ])


def memory_rows():
    return row("Память и сборка мусора", [
        lines("Память процесса", [(selector("process_working_set_bytes"), "Занято процессом"),
              (selector("system_runtime_dotnet_gc_last_collection_memory_committed_size"), "Выделено под кучу .NET"),
              (selector("dotnet_total_memory_bytes"), "Используется в куче")], unit="bytes",
              description="После рестарта раунда память должна снижаться. Рост от раунда к раунду похож на утечку."),
        lines("Куча по поколениям", [(selector("dotnet_gc_heap_size_bytes", f'gc_generation="{key}"'), name) for key, name in
              (("0", "Поколение 0"), ("1", "Поколение 1"), ("2", "Поколение 2"), ("loh", "Большие объекты"))], unit="bytes", stacked=True),
        lines("Выделение памяти", [(rate("dotnet_gc_allocated_bytes_total"), "В секунду")], unit="Bps",
              description="Чем меньше выделяется, тем реже паузы сборщика мусора."),
        lines("Паузы сборщика мусора", [(rate("system_runtime_dotnet_gc_pause_time"), "Доля времени", SERIES[7])], unit="percentunit",
              description="Доля времени, когда игра полностью стояла из-за сборки."),
        lines("Сборки мусора", [("60 * " + rate("dotnet_gc_collection_count_total", f'gc_generation="{key}"'), name)
              for key, name in (("0", "Поколение 0"), ("1", "Поколение 1"), ("2", "Поколение 2"))], unit="opm",
              description="Число сборок в минуту. Частые сборки поколения 2 самые дорогие."),
        lines("Фрагментация кучи", [(f"sum({selector('system_runtime_dotnet_gc_last_collection_heap_fragmentation_size')})", "Пустоты в куче")], unit="bytes"),
    ])


def process_rows():
    return row("Процессор и потоки", [
        lines("Процессор", [(rate("process_cpu_seconds_total"), "Занято ядер")], description="1 означает одно полностью занятое ядро."),
        lines("Потоки", [(selector("process_num_threads"), "Всего"), (selector("dotnet_threadpool_num_threads"), "Пул потоков"),
              (selector("system_runtime_dotnet_thread_pool_queue_length"), "Очередь пула")],
              description="Постоянно растущая очередь означает, что фоновым задачам не хватает потоков."),
        lines("Ожидание блокировок", [(rate("dotnet_contention_total"), "Раз в секунду")], unit="ops",
              description="Сколько раз поток ждал блокировку, занятую другим потоком."),
        dynamic("Исключения", [(rate("system_runtime_dotnet_exceptions") + " > 0", "{{error_type}}")], unit="ops",
                description="Включая обработанные. Каждое исключение стоит дорого, поэтому частые типы стоит найти в логах."),
    ])


def service_rows():
    db_time = "admin_logs_database_time"
    return row("База данных, логи и TTS", [
        lines("Запросы к базе", [(rate("db_read_ops"), "Чтение"), (rate("db_write_ops"), "Запись")], 8, unit="ops"),
        lines("Запросы в работе", [(selector("db_executing_ops"), "Сейчас")], 8, description="Рост означает, что база не успевает."),
        lines("Запись админ-логов", [(f"{rate(db_time + '_sum', window='5m')} / ({rate(db_time + '_count', window='5m')} > 0)", "Среднее время")], 8, unit="s"),
        lines("Очередь админ-логов", [(selector("admin_logs_queue"), "Раунд"), (selector("admin_logs_pre_round_queue"), "До раунда")], 8),
        lines("Админ-логи в секунду", [(rate("admin_logs_sent", window="5m"), "Записано")], 8, unit="ops"),
        dynamic("Ответ TTS, p95", [(quantile(0.95, "tts_req_timings", "type", "5m"), "{{type}}")], 8, unit="s"),
    ])


def comparison_rows():
    """Те же показатели сейчас и в прошлый период."""
    def both(expr):
        return [(expr(""), "Сейчас"), (expr(" offset $compare"), "Раньше", MUTED)]

    def tick(name, labels=""):
        return both(lambda shift: per_tick(name, labels, shift=shift))

    def change(sign):
        now = per_tick(SYSTEM, by="system", window="$__range")
        old = per_tick(SYSTEM, by="system", window="$__range", shift=" offset $compare")
        return f"topk(10, ({now if sign > 0 else old}) - on (system) ({old if sign > 0 else now}) > 0.00001)"

    note = "Серая линия: то же время суток раньше, сдвиг выбирается сверху."
    return row("До и после", [
        lines("Игроки", both(lambda s: selector("robust_player_count") + s), 8, description=note + " Сравнивайте отрезки с похожим онлайном."),
        lines("Тик", tick(TICK), 8, unit="s", description=note),
        lines("GameState", tick(AREA, 'area="GameState"'), 8, unit="s", description=note),
        lines("GameState на игрока", both(lambda s: per_player(per_tick(AREA, 'area="GameState"', shift=s), shift=s)), 8, unit="s",
              description=note + " Считается от 5 игроков."),
        lines("PhysicsSystem", tick(SYSTEM, 'system="PhysicsSystem"'), 8, unit="s", description=note),
        lines("Память процесса", both(lambda s: selector("process_working_set_bytes") + s), 8, unit="bytes", description=note),
        ranking("Стали быстрее", change(-1), "{{system}}", 12, 9, "На сколько уменьшилось среднее время на тик за выбранный период.", GOOD),
        ranking("Стали медленнее", change(1), "{{system}}", 12, 9, "На сколько выросло среднее время на тик за выбранный период.", CRITICAL),
    ])


def server_rows():
    """Все серверы рядом: удобно, когда новая сборка стоит только на одном."""
    def chart(title, expr, unit="short", description="", **kwargs):
        result = dynamic(title, [(expr, "{{job}}")], 12, 8, description, unit, **kwargs)
        result["options"]["legend"] = {"showLegend": True, "displayMode": "list", "placement": "bottom", "calcs": ["lastNotNull"]}
        return result

    state = per_tick_by_job(AREA, 'area="GameState"', job=ALL)
    return row("Сравнение серверов", [
        chart("Загрузка главного потока", rate(f"{TICK}_sum", job=ALL), "percentunit", thresholds=LOAD_STEPS),
        chart("Игроки", selector("robust_player_count", job=ALL)),
        chart("GameState на игрока", per_player(state, ALL), "s", "Среднее на тик, от 5 игроков."),
        chart("PhysicsSystem", per_tick_by_job(SYSTEM, 'system="PhysicsSystem"', job=ALL), "s", "Среднее на тик."),
        chart("Память процесса", selector("process_working_set_bytes", job=ALL), "bytes"),
        chart("Паузы сборщика мусора", rate("system_runtime_dotnet_gc_pause_time", job=ALL), "percentunit"),
    ])


def annotation(name, expr, color):
    return {"name": name, "enable": True, "hide": False, "iconColor": color, "datasource": PROMETHEUS, "expr": expr,
            "step": "60s", "titleFormat": name, "textFormat": "", "useValueForTime": False}


def dashboard():
    rows = [overview(), tick_rows(), comparison_rows(), server_rows(), system_rows(), state_rows(), network_rows(), memory_rows(),
            process_rows(), service_rows()]
    board = base.dashboard("sunrise-performance", "Sunrise · Производительность сервера",
                           "Нагрузка тика, игровых систем, рассылки состояний, сети, памяти и фоновых задач.",
                           rows, (base.STATION_UID, "Sunrise · Метрики станции"), False)
    for item in board["panels"]:
        defaults = item.get("fieldConfig", {}).get("defaults", {})
        if item["type"] == "timeseries" and defaults["unit"] == "percentunit":
            # Без этого при нулевых значениях Grafana растягивает ось до тысяч процентов.
            defaults["custom"]["axisSoftMax"] = 0.05
    board["tags"] = ["sunrise", "performance"]
    jobs = {"type": "query", "datasource": PROMETHEUS, "query": "label_values(robust_server_uptime, job)", "refresh": 1, "sort": 1, "hide": 0}
    compare = [("Вчера", "1d"), ("Позавчера", "2d"), ("Неделю назад", "7d")]
    board["templating"]["list"] = [
        {**jobs, "name": "server", "label": "Сервер", "multi": False, "includeAll": False},
        {"name": "compare", "label": "Сравнить с", "type": "custom", "multi": False, "includeAll": False, "hide": 0,
         "query": ",".join(f"{text} : {value}" for text, value in compare),
         "current": {"selected": True, "text": compare[0][0], "value": compare[0][1]},
         "options": [{"selected": i == 0, "text": text, "value": value} for i, (text, value) in enumerate(compare)]},
        {**jobs, "name": "servers", "label": "Серверы для сравнения", "multi": True, "includeAll": True, "allValue": ".+",
         "current": {"text": "All", "value": "$__all"}},
    ]
    board["annotations"]["list"] = [
        annotation("Новый раунд", f"changes({selector('ss14_round_number')}[1m]) > 0", SERIES[0]),
        annotation("Перезапуск сервера", f"changes({selector('process_start_time_seconds')}[1m]) > 0", CRITICAL),
    ]
    return board


def check_metrics(board):
    code = "\n".join((ROOT / path).read_text(encoding="utf-8-sig") for path in SOURCES)
    exported = set(re.findall(r'"([a-z0-9]+(?:_[a-z0-9]+)+)"', code)) | RUNTIME
    text = json.dumps([p.get("targets", []) for p in board["panels"]] + board["annotations"]["list"])
    names = set(re.findall(r"\b([a-z][a-z0-9]*(?:_[a-z0-9]+)+)\{", text))
    used = {name if name in exported else re.sub(r"_(sum|count|bucket)$", "", name) for name in names}
    if used - exported:
        raise SystemExit(f"Нет в коде: {sorted(used - exported)}")
    print(f"{board['title']}: {len(used)} метрик, {sum(p['type'] != 'row' for p in board['panels'])} панелей. Файл: {OUTPUT}")


if __name__ == "__main__":
    result = dashboard()
    check_metrics(result)
    OUTPUT.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
