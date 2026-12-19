ent-SunriseInstantCamera = полароид
    .desc = Печатает фотографию сразу после съёмки. Одной кассеты хватает на десять кадров.
ent-SunriseTravelCamera = { ent-SunriseInstantCamera }
    .desc = { ent-SunriseInstantCamera.desc }
ent-SunriseCameraFilm = кассета фотоплёнки
    .desc = Плёнка на десять кадров. Вставьте в полароид, когда закончится предыдущая кассета.
ent-SunrisePhotograph = моментальный снимок
    .desc = Небольшая фотография в чёрной рамке.
sunrise-camera-remaining = Осталось кадров: { $count }
sunrise-camera-status-shots = Кадры: [color=fuchsia]{ $current }/{ $max }[/color]
sunrise-camera-not-empty = Сначала закончите текущую плёнку.
sunrise-camera-loaded = Новая кассета установлена.
