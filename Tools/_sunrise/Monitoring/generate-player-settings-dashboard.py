"""Собирает Grafana-дашборд из каталога настроек и подписей игровых действий."""

import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
DESTINATION = Path(__file__).with_name("player-settings.json")
DATASOURCE = {"type": "prometheus", "uid": "${DS_PROMETHEUS}"}
COLORS = ["#5794F2", "#73BF69", "#B877D9", "#FFB357", "#56D2D1", "#F2495C"]

# Последнее поле — коэффициент перевода сохранённого значения в проценты ползунка.
GROUPS = {
    "Синтез речи": """
tts.client_enabled|Синтез речи
tts.queue_enabled|Очередь сообщений гарнитуры
tts.radio_ghost_enabled|Гарнитура в режиме призрака
tts.lobby_others_enabled|Сообщения других игроков в лобби
tts.admin_chat_enabled|Сообщения в админ-чате
tts.volume|Речь сущностей|100
tts.radio_volume|Гарнитура|100
tts.announce_volume|Станционные динамики|100
""",
    "Всплывающий текст": """
popups.enhanced|Новые плашки уведомлений
popups.enhanced_emotes|Новые плашки эмоций и действий
popups.animations|Анимация уведомлений
popups.avoid_overlap|Раздвигать уведомления
popups.theme|Оформление уведомлений
popups.scale|Масштаб текста|100
popups.duration|Длительность уведомлений|100
popups.background_opacity|Непрозрачность фона уведомлений|100
""",
    "Оверлей урона": """
damage_popups.enable|Оверлей урона
damage_popups.self|Урон по себе
damage_popups.structures|Урон по структурам
popups.healing|Показывать лечение
popups.fractions|Дробные значения урона
popups.enhanced_damage|Новые плашки урона и лечения
popups.icons|Иконки рядом с числами
damage_popups.animations|Анимация чисел
damage_popups.avoid_overlap|Раздвигать числа
damage_popups.theme|Оформление чисел
popups.number_scale|Масштаб чисел|100
damage_popups.duration|Длительность показа чисел|100
damage_popups.background_opacity|Непрозрачность фона чисел|100
""",
    "Интерфейс и чат": """
chat.enable_fancy_bubbles|Пузыри речи
chat.fancy_name_background|Фон имени в пузырях
chat.auto_fill_highlights|Автозаполнение подсветки
chat_icon.enable|Иконки профессий в чате
chat_icon_pointing.enable|Иконки указаний в чате
accessibility.enable_color_name|Индивидуальные цвета имён
hud.show_looc_above_head|LOOC над персонажем
hud.held_item_show|Предмет в руке у курсора
ui.chat_follow_button|Кнопка следования в чате
ooc.show_ooc_patron_color|Цвет спонсора в OOC
discord.enabled|Интеграция Discord
ui.layout|Расположение интерфейса
interface.theme|Тема интерфейса
chat.highlights_color|Цвет подсветки чата
accessibility.chat_window_transparency|Непрозрачность чата|100
accessibility.speech_bubble_text_opacity|Непрозрачность текста пузырей|100
accessibility.speech_bubble_speaker_opacity|Непрозрачность имени в пузырях|100
accessibility.speech_bubble_background_opacity|Непрозрачность фона пузырей|100
""",
    "Графика и производительность": """
display.vsync|Вертикальная синхронизация
hud.fps_counter_visible|Счётчик FPS
light.ambient_occlusion|Затенение окружения
light.soft_shadows|Мягкие тени
light.blur|Размытие освещения
parallax.low_quality|Упрощённый параллакс
viewport.scale_render|Изображение высокого разрешения
viewport.stretch|Растягивать изображение
viewport.vertical_fit|Подгонять высоту окна просмотра
sunrise.light_bloom_enabled|Свечение
sunrise.light_tonemap|Мягкое освещение
sunrise.gi|Отражённый свет
sunrise.gi_emission|Отражённый свет: экраны и лампы
sunrise.gi_starlight|Отражённый свет: звёздный свет
sunrise.gi_surface_color|Отражённый свет: цвет поверхностей
sunrise.scotopic_vision|Сумеречное зрение
sunrise.vignette|Виньетка
sunrise.film_grain|Плёночное зерно
sunrise.dust_motes|Пылинки
sunrise.heat_haze|Марево
sunrise.floor_gloss|Блики на полу
sunrise.soft_fov|Мягкий край обзора
sunrise.impact_effects|Эффекты урона и взрывов
sunrise.color_grading|Цветокоррекция тревоги
display.windowmode|Режим окна
particles.quality|Качество частиц
display.max_fps|Ограничение FPS
display.uiScale|Масштаб интерфейса|100
light.resolution_scale|Разрешение освещения|100
viewport.scaling_filter|Фильтр масштабирования
viewport.fixed_scale_factor|Масштаб игрового окна
viewport.width|Ширина игрового окна
viewport.sharpness_strength|Резкость|10
viewport.snap_tolerance_margin|Допуск целочисленного масштабирования
sunrise.light_bloom_strength|Яркость свечения|100
sunrise.light_bloom_threshold|Порог свечения|100
sunrise.light_bloom_radius|Радиус свечения
sunrise.light_boost|Сила света|100
sunrise.screen_brightness|Яркость изображения|100
sunrise.gi_rays|Качество отражённого света (лучи)
sunrise.gi_resolution|Разрешение отражённого света|100
sunrise.scotopic_vision_strength|Сила сумеречного зрения|100
sunrise.vignette_strength|Сила виньетки|100
sunrise.film_grain_strength|Сила плёночного зерна|100
sunrise.dust_motes_strength|Сила пылинок|100
sunrise.heat_haze_strength|Сила марева|100
sunrise.floor_gloss_strength|Сила бликов на полу|100
sunrise.soft_fov_strength|Сила мягкого края обзора|100
sunrise.impact_effects_strength|Сила эффектов урона и взрывов|100
sunrise.color_grading_strength|Сила цветокоррекции тревоги|100
""",
    "Звук и музыка": """
audio.hrtf|Объёмный звук HRTF
audio.mute_unfocused|Приглушать неактивное окно
ambience.lobby_music_enabled|Музыка лобби
ambience.restart_sounds_enabled|Звуки перезапуска раунда
ambience.event_music_enabled|Музыка событий
audio.admin_sounds_enabled|Музыка администраторов
audio.bwoink_sound_enabled|Звук обращения администрации
tape_player.client_enabled|Переносные колонки
jump.sound_disable|Отключён звук прыжка
vote.music_disable|Отключена музыка голосования
music.round_end_music_enabled|Музыка конца раунда
ghost.mute_role_notification|Отключён звук гост-ролей
heartbeat.play_sound|Сердцебиение
audio.device|Выбор аудиоустройства
audio.mastervolume|Общая громкость|33.3333333333
midi.volume|Музыкальные инструменты|400
ambience.music_volume|Музыка окружения|33.3333333333
ambience.volume|Звуки окружения|33.3333333333
ambience.lobby_music_volume|Лобби и окончание раунда|33.3333333333
audio.interface_volume|Громкость интерфейса|50
ambience.max_sounds|Лимит фоновых звуков
""",
    "Лобби": """
lobby.background|Тип фона лобби
lobby.art|Арт лобби
lobby.animation|Анимация лобби
lobby.parallax|Параллакс лобби
lobby.lobby_opacity|Непрозрачность фона|100
lobby.unload_resources|Выгружать ресурсы лобби
""",
    "Доступность": """
accessibility.colorblind_friendly|Режим для дальтоников
accessibility.reduced_motion|Уменьшение движения
accessibility.disable_ai_static|Отключены помехи ИИ
accessibility.disable_blurry_vision|Отключено размытие зрения
accessibility.disable_drunk_overlay|Отключён эффект опьянения
accessibility.disable_flash_effect|Отключены вспышки
accessibility.disable_heat_distortion|Отключено тепловое искажение
accessibility.disable_nv_noise|Отключены помехи ночного зрения
accessibility.disable_rainbow_overlay|Отключены радужные эффекты
accessibility.disable_singulo_warp|Отключено искажение сингулярности
""",
    "Параметры управления": """
control.hold_to_attack_melee|Удерживать для ближнего боя
control.hold_to_attack_ranged|Удерживать для стрельбы
control.toggle_walk|Ходьба переключателем
scope.hold_look_up|Удерживать для прицеливания
display.use_US_QWERTY_hotkeys|Клавиши по раскладке QWERTY
control.static_storage_ui|Неподвижный интерфейс хранения
control.opaque_storage_background|Непрозрачный фон хранения
hud.combat_mode_indicators_point_show|Индикатор боевого режима
""",
    "Административные настройки": """
ui.admin_overlay_playtime|Игровое время в оверлее
ui.admin_overlay_starting_job|Начальная профессия в оверлее
ui.admin_strip_menu_overlay_default|Оверлей раздевания по умолчанию
ui.admin_overlay_antag_format|Формат метки антагониста
ui.admin_overlay_symbol_style|Символ антагониста в оверлее
ui.admin_player_tab_color|Цвета списка игроков
ui.admin_player_tab_role|Роли в списке игроков
ui.admin_player_tab_symbols|Символы в списке игроков
ui.admin_overlay_ghost_fade_distance|Дистанция затухания оверлея
ui.admin_overlay_ghost_hide_distance|Дистанция скрытия оверлея
ui.admin_overlay_merge_distance|Группировка меток оверлея|100
""",
}

VALUE_NAMES = {
    "true": "Включено", "false": "Выключено", "unknown": "Нет данных",
    "default": "По умолчанию", "custom": "Свой вариант", "other": "Другие комбинации",
    "unbound": "Не назначено", "Random": "Случайный", "Art": "Арт", "Animation": "Анимация",
    "Parallax": "Параллакс", "doafter": "Пиксельное", "pixel": "Пиксельное", "minimal": "Минималистичное",
    "nearest": "Пиксельный", "bilinear": "Сглаженный", "Default": "Стандартное",
    "Separated": "Раздельное", "Combined": "Совмещённое", "Off": "Выключено",
    "Basic": "Общий символ", "Specific": "Особый символ", "Binary": "Общая метка",
    "Roletype": "Тип роли", "RoleType": "Тип роли", "Subtype": "Подтип",
    "Character": "Персонаж", "Both": "Персонаж и роль", "RoleTypeSubtype": "Тип и подтип",
    "SubtypeRoleType": "Подтип и тип",
    "#17FFC1FF": "По умолчанию (#17FFC1)",
}


def load_prototype_names():
    """Читает русские подписи тем интерфейса и фонов лобби из прототипов и локализации."""
    ftls = {}
    for path in sorted((ROOT / "Resources/Locale/ru-RU").rglob("*.ftl")):
        for key, label in re.findall(r'^([\w-]+)\s*=\s*(.+)$', path.read_text(encoding="utf-8-sig", errors="ignore"), re.M):
            ftls[key] = label.strip()
    mapped = {"interface.theme": {}, "lobby.art": {}, "lobby.animation": {}, "lobby.parallax": {}}
    for path in sorted((ROOT / "Resources/Prototypes").rglob("*.yml")):
        text = path.read_text(encoding="utf-8-sig", errors="ignore")
        for pid, key in re.findall(r'- type: hudTheme\s*\n\s*id:\s*(\S+)\s*\n\s*name:\s*(\S+)', text):
            mapped["interface.theme"][pid] = ftls.get(key, pid)
        for kind, setting, prefix in [
            ("lobbyArt", "lobby.art", "lobby-art-"),
            ("lobbyAnimation", "lobby.animation", "lobby-animation-"),
            ("lobbyParallax", "lobby.parallax", "lobby-parallax-"),
        ]:
            for pid in re.findall(rf'- type: {kind}\s*\n\s*id:\s*(\S+)', text):
                mapped[setting][pid] = ftls.get(prefix + pid, pid)
    return mapped


PROTOTYPE_NAMES = load_prototype_names()


def source_catalog():
    """Получает настоящие имена CVars и типы из исходников, без копирования числовых значений."""
    found = {}
    pattern = re.compile(r'CVarDef<([^>]+)>\s+(\w+)\s*=\s*CVarDef\.Create(?:<[^>]+>)?\(\s*"([^"]+)"', re.S)
    for prefix, root in [("CCVars", "Content.Shared/CCVar"),
                         ("SunriseSettingsCVars", "Content.Shared/_Sunrise/SunriseCCVars"),
                         ("CVars", "RobustToolbox/Robust.Shared")]:
        for path in (ROOT / root).rglob("*.cs"):
            for kind, name, key in pattern.findall(path.read_text(encoding="utf-8-sig")):
                found[prefix + "." + name] = (key, kind)
    catalog = (ROOT / "Content.Shared/_Sunrise/Options/SettingsMetricsCatalog.cs").read_text(encoding="utf-8-sig")
    declarations = catalog.split("private static readonly BoundKeyFunction[]")[0]
    fields = re.findall(r'\b(?:CCVars|CVars|SunriseSettingsCVars)\.\w+', declarations)
    resolved = {found[field][0]: found[field][1] for field in fields}
    definition = (ROOT / "Content.Shared/_Sunrise/Options/SettingsMetricDefinition.cs").read_text(encoding="utf-8-sig")
    bounds = re.search(r'NumericBounds\s*=\s*\[([^]]+)\]', definition, re.S).group(1)
    return resolved, [float(value) for value in re.findall(r'-?\d+(?:\.\d+)?', bounds)]


KINDS, BOUNDS = source_catalog()
TITLES = {}
FORMATS = {}
for group in GROUPS.values():
    for line in group.strip().splitlines():
        key, title, *formatting = line.split("|")
        if key in TITLES:
            raise ValueError("Повтор настройки: " + key)
        TITLES[key] = title
        FORMATS[key] = float(formatting[0]) if formatting else None
if set(KINDS) != set(TITLES):
    raise ValueError(f"Каталог и дашборд расходятся: отсутствуют {set(KINDS) - set(TITLES)}, лишние {set(TITLES) - set(KINDS)}")


def quoted(value):
    return json.dumps(value, ensure_ascii=False)


def series(keys=None, values=None, population="$population"):
    filters = [f'instance="$instance"', f'population="{population}"']
    if keys:
        filters.append("setting=~" + quoted("|".join(re.escape(key) for key in keys)))
    if values:
        filters.append("value=~" + quoted(values))
    return "sunrise_player_settings{" + ",".join(filters) + "}"


def respondents(population):
    return f'sum(sunrise_player_settings_respondents{{instance="$instance",population="{population}"}})'


def defaults():
    return {"unit": "short", "min": 0, "decimals": 0, "noValue": "Нет данных",
            "color": {"mode": "palette-classic"}, "custom": {"hideFrom": {"legend": False, "tooltip": False, "viz": False}}}


def target(expression, ref="A", legend="{{value}}", instant=True, table=False):
    return {"refId": ref, "expr": expression, "legendFormat": legend, "instant": instant,
            "range": not instant, "format": "table" if table else "time_series", "editorMode": "code"}


def property_override(name, properties):
    return {"matcher": {"id": "byName", "options": name},
            "properties": [{"id": key, "value": value} for key, value in properties.items()]}


def display_number(value):
    return f"{value:.1f}".rstrip("0").rstrip(".") if value % 1 else str(int(value))


def overrides(key):
    names = {"unknown": VALUE_NAMES["unknown"]}
    if KINDS[key] in ("bool", "string"):
        names.update(VALUE_NAMES)
        if key in PROTOTYPE_NAMES:
            names.update(PROTOTYPE_NAMES[key])
        if key == "chat.highlights_color":
            names["custom"] = "Свой цвет"
    elif key == "display.windowmode":
        names.update({"up_to_0": "Оконный", "up_to_1": "Полноэкранный"})
    elif key == "particles.quality":
        names.update({"up_to_0": "Выключены", "up_to_1": "Низкое", "up_to_2": "Среднее", "up_to_3": "Высокое"})
    else:
        previous = None
        scale = FORMATS[key] or 1
        suffix = " %" if FORMATS[key] else ""
        for bound in BOUNDS:
            label = "up_to_" + format(bound, ".15g")
            upper = display_number(bound * scale)
            lower = display_number(previous * scale) if previous is not None else None
            names[label] = (f"≤ {upper}" if previous is None or bound == 0 else f"{lower}–{upper}") + suffix
            previous = bound
        names["above_8192"] = "> " + display_number(8192 * scale) + suffix
        if key == "display.max_fps":
            names["up_to_0"] = "Без ограничения"
        if key == "display.uiScale":
            names["up_to_0"] = "Автоматически"
    result = []
    for raw, title in names.items():
        props = {"displayName": title}
        if raw in ("true", "false", "unknown"):
            props["color"] = {"mode": "fixed", "fixedColor": {"true": "green", "false": "dark-red", "unknown": "gray"}[raw]}
        result.append(property_override(raw, props))
    return result


PANELS = []
NEXT_ID = 1
Y = 0


def panel(kind, title, x, y, width, height, targets=None, description=""):
    global NEXT_ID
    result = {"id": NEXT_ID, "type": kind, "title": title, "description": description,
              "gridPos": {"x": x, "y": y, "w": width, "h": height},
              "datasource": dict(DATASOURCE), "fieldConfig": {"defaults": defaults(), "overrides": []},
              "targets": targets or [], "transparent": False}
    NEXT_ID += 1
    return result


def row(title, collapsed=False):
    global Y
    result = panel("row", title, 0, Y, 24, 1)
    result.update(collapsed=collapsed, panels=[])
    PANELS.append(result)
    Y += 1
    return result


def distribution(key, x, y, overview=False, width=6, height=8, force_bar=False):
    categorical = not force_bar and (KINDS[key] in ("bool", "string") or key in ("display.windowmode", "particles.quality"))
    extra = ""
    if key == "ui.layout":
        extra = " «Свой вариант» — нестандартное значение из общего конфига других серверов; в игре отображается как «Стандартное»."
    elif key == "chat.highlights_color":
        extra = " Для подсветки собирается только стандартный цвет; остальные объединены в «Свой цвет»."
    result = panel("piechart" if categorical else "bargauge", TITLES[key], x, y, width, height,
                   [target(f"sort_desc(sum by (value) ({series([key])}) > 0)" if force_bar else f"sum by (value) ({series([key])}) > 0")],
                   "Последний снимок каждого игрока выбранной аудитории. " +
                   ("В легенде — число игроков и доля каждого варианта." if categorical else
                    "Подпись полосы — значение настройки, число справа — количество игроков с ним." if force_bar else
                    "Числа собраны в непересекающиеся интервалы: левая граница не включена, правая включена. "
                    "Подпись полосы — интервал настройки, число справа — количество игроков в нём. "
                    "Это распределение игроков, а не среднее значение. Проценты громкости приведены к шкале ползунка.") + extra)
    result["fieldConfig"]["overrides"] = overrides(key)
    if categorical:
        result["options"] = {"pieType": "donut", "displayLabels": ["percent"], "tooltip": {"mode": "single", "sort": "desc"},
                             "legend": {"displayMode": "table", "placement": "bottom", "values": ["value", "percent"]},
                             "reduceOptions": {"values": False, "calcs": ["lastNotNull"], "fields": ""}}
    else:
        result["fieldConfig"]["defaults"]["unit"] = "suffix: чел."
        result["options"] = {"orientation": "horizontal", "displayMode": "gradient", "showUnfilled": False,
                             "valueMode": "color", "namePlacement": "top", "textMode": "value_and_name",
                             "sizing": "manual", "minVizHeight": 24 if force_bar else 36, "maxVizHeight": 32 if force_bar else 48,
                             "reduceOptions": {"values": False, "calcs": ["lastNotNull"], "fields": ""}}
    return result


def switches(keys, y):
    known = f"sum by (setting) ({series(keys, 'true|false')})"
    enabled = f"sum by (setting) ({series(keys, 'true')})"
    expression = f"sort_desc(100 * ({enabled} or on (setting) (0 * {known})) / on (setting) {known})"
    result = panel("bargauge", "Включённые переключатели · % игроков", 0, y, 24, max(5, (len(keys) + 1) // 2 + 2),
                   [target(expression, legend="{{setting}}")],
                   "Доля игроков, сохранивших включённый переключатель. Каждый процент рассчитан по известным ответам "
                   "на эту настройку; отсутствие ответов не считается выключением. Зависимые галочки показаны независимо от главной.")
    result["fieldConfig"]["defaults"].update(unit="percent", max=100, decimals=1, color={"mode": "fixed", "fixedColor": "blue"})
    result["fieldConfig"]["overrides"] = [property_override(key, {"displayName": TITLES[key]}) for key in keys]
    result["options"] = {"orientation": "horizontal", "displayMode": "gradient", "showUnfilled": True,
                         "valueMode": "color", "namePlacement": "left", "textMode": "value_and_name",
                         "sizing": "manual", "minVizHeight": 22,
                         "maxVizHeight": 30, "reduceOptions": {"values": False, "calcs": ["lastNotNull"], "fields": ""}}
    return result


row("Обзор аудитории")
for index, (title, population) in enumerate([
    ("В выбранной аудитории", "$population"), ("Всего в базе", "all"),
    ("Активны за 30 дней", "active_30d"), ("С данными онлайн", "online"),
]):
    item = panel("stat", title, index * 6, Y, 6, 4, [target(respondents(population))],
                 "Количество уникальных игроков с принятым снимком настроек. Это не число всех зарегистрированных игроков.")
    item["fieldConfig"]["defaults"]["color"] = {"mode": "fixed", "fixedColor": COLORS[index]}
    item["options"] = {"colorMode": "value", "graphMode": "none", "textMode": "auto", "justifyMode": "center",
                       "reduceOptions": {"calcs": ["lastNotNull"], "values": False}}
    PANELS.append(item)
Y += 4
item = panel("timeseries", "Как меняется размер аудитории", 0, Y, 16, 7,
             [target(respondents(population), chr(65 + i), title, instant=False)
              for i, (population, title) in enumerate([("all", "Вся база"), ("active_30d", "Активны за 30 дней"), ("online", "Онлайн")])],
             "Состояние числа игроков во времени. Это не количество изменений настроек за период.")
item["fieldConfig"]["defaults"]["custom"] = {"drawStyle": "line", "lineWidth": 2, "fillOpacity": 10,
    "spanNulls": False, "showPoints": "never", "axisLabel": "Игроков", "stacking": {"mode": "none", "group": "A"}}
item["options"] = {"legend": {"displayMode": "table", "placement": "bottom", "calcs": ["lastNotNull"]},
                   "tooltip": {"mode": "multi", "sort": "desc"}}
PANELS.append(item)
item = panel("text", "Как читать эти данные", 16, Y, 8, 7)
item["options"] = {"mode": "markdown", "content":
    "**Последние настройки уникальных игроков**\n\n"
    "Кольца показывают варианты выбора, полосы — распределения и доли включённых переключателей. "
    "В легендах указаны реальные числа игроков.\n\n"
    "Аудитория применяется ко всем разделам. Срез «вся база» сохраняет данные после отключения. "
    "При маленькой выборке смотрите на число ответов, а не только на проценты.\n\n"
    "Один сервер выбран специально: данные общей БД нельзя складывать повторно. "
    "Ниже — сохранённые предпочтения, а не замеры FPS или громкости звука."}
PANELS.append(item)
Y += 7
for i, key in enumerate(["tts.client_enabled", "damage_popups.enable", "popups.theme", "display.windowmode"]):
    PANELS.append(distribution(key, i * 6, Y, overview=True))
Y += 8

for title, declarations in GROUPS.items():
    container = row(title, collapsed=title == "Административные настройки")
    start = Y
    destination = container["panels"] if container["collapsed"] else PANELS
    keys = [line.split("|")[0] for line in declarations.strip().splitlines()]
    toggles = [key for key in keys if KINDS[key] == "bool"]
    choices = [key for key in keys if KINDS[key] != "bool"]
    if toggles:
        item = switches(toggles, Y)
        destination.append(item)
        Y += item["gridPos"]["h"]
    wide_keys = {"lobby.art", "lobby.animation", "lobby.parallax"}
    regular_choices = [key for key in choices if key not in wide_keys]
    wide_choices = [key for key in choices if key in wide_keys]
    for index, key in enumerate(regular_choices):
        destination.append(distribution(key, index % 4 * 6, Y + index // 4 * 8))
    Y += (len(regular_choices) + 3) // 4 * 8
    for index, key in enumerate(wide_choices):
        destination.append(distribution(key, index % 2 * 12, Y + index // 2 * 12, width=12, height=12, force_bar=True))
    Y += (len(wide_choices) + 1) // 2 * 12
    if container["collapsed"]:
        Y = start


def action_names():
    result = {}
    for directory in [ROOT / "Resources/Locale/ru-RU", ROOT / "RobustToolbox/Resources/Locale/ru-RU"]:
        for path in directory.rglob("*.ftl"):
            for name, title in re.findall(r'^ui-options-function-([\w-]+)\s*=\s*(.+)$', path.read_text(encoding="utf-8-sig"), re.M):
                result[name] = title.strip()
    source = (ROOT / "Content.Shared/_Sunrise/Options/SettingsMetricsCatalog.cs").read_text(encoding="utf-8-sig")
    functions = re.findall(r'(?:ContentKeyFunctions|EngineKeyFunctions)\.\w+', source.split("KeysToCollect =")[1].split("];", 1)[0])
    # Эти функции добавляются каталогом через GetHotbarBoundKeys, а не отдельными объявлениями.
    hotbar_source = (ROOT / "Content.Shared/Input/ContentKeyFunctions.cs").read_text(encoding="utf-8-sig")
    hotbar_block = hotbar_source.split("GetHotbarBoundKeys()")[1].split("};", 1)[0]
    functions += ["ContentKeyFunctions." + name for name in dict.fromkeys(re.findall(r'\bHotbar(?:Shift)?\d\b', hotbar_block))]
    # Имя поля может отличаться от передаваемого ID: UseItemInHand означает ActivateItemInHand.
    identifiers = {}
    for owner, definitions in [
        ("ContentKeyFunctions", hotbar_source),
        ("EngineKeyFunctions", (ROOT / "RobustToolbox/Robust.Shared/Input/KeyFunctions.cs").read_text(encoding="utf-8-sig")),
    ]:
        identifiers.update({owner + "." + field: value for field, value in
                            re.findall(r'BoundKeyFunction\s+(\w+)\s*=\s*"([^"]+)"', definitions)})
    extra_names = {"UIRightClick": "ПКМ в интерфейсе"}
    names = {}
    for function in functions:
        name = identifiers[function]
        kebab = re.sub(r'([a-z0-9])([A-Z])', r'\1-\2', re.sub(r'([A-Z])([A-Z][a-z])', r'\1-\2', name)).lower()
        label = result.get(kebab, extra_names.get(name))
        hotbar = re.fullmatch(r'Hotbar(Shift|Alt|Ctrl)?(\d)', name)
        if hotbar:
            label = "Панель быстрого доступа · " + (hotbar[1] + "+" if hotbar[1] else "") + hotbar[2]
        if label is None:
            raise ValueError("Нет русского названия действия: " + name)
        names["input.binding." + name] = label
    return names


row("Управление · три популярные основные комбинации")
raw = 'sunrise_player_settings{instance="$instance",population="$population",setting=~"input[.]binding[.].+",value!~"unknown|default|custom"}'
counts = f"sum by (setting, value) ({raw}) > 0"
denominator = f"sum by (setting) ({raw})"
shares = f"100 * ({counts}) / on (setting) group_left() ({denominator})"
queries = []
for rank in range(1, 4):
    candidates = shares if rank == 1 else f"({shares}) unless on (setting, value) topk by (setting) ({rank - 1}, {shares})"
    ranked = f"topk by (setting) (1, {candidates})"
    query = f'sum by (setting, key{rank}) (label_replace({ranked}, "key{rank}", "$1", "value", "(.+)"))'
    queries.append(target(query, chr(64 + rank), table=True))
queries.append(target(denominator, "D", table=True))
item = panel("table", "Основная комбинация для каждого действия", 0, Y, 24, 18, queries,
             "Три самых популярных основных назначения: клавиша и её модификаторы. Доли посчитаны среди игроков "
             "с новым форматом данных для конкретного действия. Дополнительная привязка не учитывается. "
             "Старые default/custom не превращаются в выдуманные клавиши; они исчезнут из старых снимков по мере обновления игроков.")
item["transformations"] = [
    {"id": "joinByField", "options": {"byField": "setting", "mode": "outerTabular"}},
    {"id": "filterFieldsByName", "options": {"include": {"names": ["setting", "key1", "Value #A", "key2", "Value #B", "key3", "Value #C", "Value #D"]}}},
    # Убираем добавленные Grafana имена исходных кадров из отображаемых имён колонок.
    {"id": "renameByRegex", "options": {"regex": r"^(setting|key[123]|Value #[ABCD])(?: .+)?$", "renamePattern": "$1"}},
    # Табличное соединение нескольких ответов может оставлять частично заполненные строки одного действия.
    # Берём известное значение каждой колонки, не суммируя повторяющиеся доли и число ответов.
    {"id": "groupBy", "options": {"fields": {
        "setting": {"operation": "groupby", "aggregations": []},
        **{name: {"operation": "aggregate", "aggregations": ["lastNotNull"]}
           for name in ["key1", "Value #A", "key2", "Value #B", "key3", "Value #C", "Value #D"]},
    }}},
    {"id": "organize", "options": {"indexByName": {name: index for index, name in enumerate([
        "setting", "key1 (lastNotNull)", "Value #A (lastNotNull)", "key2 (lastNotNull)",
        "Value #B (lastNotNull)", "key3 (lastNotNull)", "Value #C (lastNotNull)", "Value #D (lastNotNull)"])},
        "renameByName": {"setting": "Действие", "key1 (lastNotNull)": "№1", "key2 (lastNotNull)": "№2",
                         "key3 (lastNotNull)": "№3", "Value #A (lastNotNull)": "Доля №1",
                         "Value #B (lastNotNull)": "Доля №2", "Value #C (lastNotNull)": "Доля №3",
                         "Value #D (lastNotNull)": "Ответов"}}},
]
item["fieldConfig"]["defaults"]["noValue"] = "—"
item["fieldConfig"]["overrides"] = [property_override("Действие", {"custom.width": 400,
    "mappings": [{"type": "value", "options": {key: {"text": name} for key, name in action_names().items()}}]})]
item["fieldConfig"]["overrides"].append(property_override("Ответов", {"custom.width": 90}))
for rank in range(1, 4):
    item["fieldConfig"]["overrides"].append(property_override(f"Доля №{rank}", {"unit": "percent", "decimals": 1,
        "min": 0, "max": 100, "custom.width": 95, "custom.cellOptions": {"type": "gauge", "mode": "gradient"}}))
    item["fieldConfig"]["overrides"].append(property_override(f"№{rank}", {"custom.width": 170, "mappings": [{"type": "value", "options": {
        "unbound": {"text": "Не назначено"}, "other": {"text": "Другая комбинация"}, "MouseLeft": {"text": "ЛКМ"},
        "MouseRight": {"text": "ПКМ"}, "MouseMiddle": {"text": "СКМ"}, "Space": {"text": "Пробел"}, "Return": {"text": "Enter"}}}]}))
item["options"] = {"showHeader": True, "cellHeight": "sm", "footer": {"show": False},
                   "sortBy": [{"displayName": "Действие", "desc": False}]}
PANELS.append(item)
Y += 18

container = row("Исходные значения · выгрузка и поиск", collapsed=True)
item = panel("table", "Все сохранённые настройки", 0, Y, 24, 14,
             [target(f"sum by (setting, value) ({series()}) > 0", table=True)],
             "Технические имена и исходные интервалы доступны для проверки данных и экспорта CSV через Inspect → Data.")
item["transformations"] = [{"id": "organize", "options": {"excludeByName": {"Time": True},
    "renameByName": {"setting": "Настройка", "value": "Значение", "Value": "Игроков"}}}]
item["options"] = {"showHeader": True, "cellHeight": "sm", "footer": {"show": False}}
container["panels"].append(item)

DASHBOARD = {
    "id": None, "uid": "sunrise-player-settings", "title": "Sunrise · предпочтения игроков", "description":
    "Обзор сохранённых настроек аудитории и популярных основных клавиш. Последние снимки уникальных игроков, без двойного подсчёта общей БД.",
    "tags": ["sunrise", "settings", "audience"], "timezone": "browser", "schemaVersion": 39, "version": 7,
    "refresh": "1m", "time": {"from": "now-30d", "to": "now"}, "editable": True,
    "__inputs": [{"name": "DS_PROMETHEUS", "label": "Prometheus игрового сервера", "description": "Выбирается один раз при импорте.",
                  "type": "datasource", "pluginId": "prometheus", "pluginName": "Prometheus"}],
    "templating": {"list": [
        {"name": "population", "label": "Аудитория", "type": "custom",
         "query": "Вся накопленная аудитория : all,Активные за 30 дней : active_30d,Текущий онлайн : online",
         "current": {"text": "Вся накопленная аудитория", "value": "all"}, "multi": False, "includeAll": False},
        {"name": "instance", "label": "Сервер", "type": "query", "datasource": dict(DATASOURCE),
         "query": "label_values(sunrise_player_settings_respondents, instance)", "refresh": 1, "includeAll": False,
         "multi": False, "sort": 1, "regex": ""},
    ]}, "panels": PANELS,
}

if __name__ == "__main__":
    DESTINATION.write_text(json.dumps(DASHBOARD, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Собрано настроек: {len(TITLES)}; файл: {DESTINATION}")
