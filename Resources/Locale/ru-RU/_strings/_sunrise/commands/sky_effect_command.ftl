cmd-skyeffectadd-desc = Запускает эффект неба на указанной карте.
cmd-skyeffectadd-help =
    Использование: { $command } <mapId> <effect> [durationSeconds]
    Если указать 0 или пропустить длительность, комета и корабли совершат один пролёт. Остальные эффекты останутся до вызова skyeffectclear.
cmd-skyeffectadd-unknown-effect = Неизвестный эффект неба: { $effect }.
cmd-skyeffectadd-invalid-duration = Некорректная длительность { $duration }. Укажите 0 или положительное число секунд.
cmd-skyeffectadd-started = Эффект неба { $effect } запущен на карте { $mapId } с id { $id }.
cmd-skyeffectadd-hint-map = id карты
cmd-skyeffectadd-hint-effect = эффект неба
cmd-skyeffectadd-hint-duration = [длительность в секундах, 0 — по умолчанию]

cmd-skyeffectclear-desc = Плавно гасит все эффекты неба на указанной карте.
cmd-skyeffectclear-help = Использование: { $command } <mapId>
cmd-skyeffectclear-cleared = Эффекты неба на карте { $mapId } угасают.
