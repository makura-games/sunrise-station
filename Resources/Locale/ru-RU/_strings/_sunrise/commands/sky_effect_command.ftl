cmd-skyeffectadd-desc = Запускает эффект неба на указанной карте.
cmd-skyeffectadd-help =
    Использование: { $command } <mapId> <effect> [durationSeconds]
    Без длительности эффект остаётся активным до вызова skyeffectclear.
cmd-skyeffectadd-unknown-effect = Неизвестный эффект неба: { $effect }.
cmd-skyeffectadd-invalid-duration = Некорректная длительность: { $duration }. Ожидается положительное число секунд.
cmd-skyeffectadd-started = Эффект неба { $effect } запущен на карте { $mapId } с id { $id }.
cmd-skyeffectadd-hint-map = id карты
cmd-skyeffectadd-hint-effect = эффект неба
cmd-skyeffectadd-hint-duration = [длительность в секундах]

cmd-skyeffectclear-desc = Плавно гасит все эффекты неба на указанной карте.
cmd-skyeffectclear-help = Использование: { $command } <mapId>
cmd-skyeffectclear-cleared = Эффекты неба на карте { $mapId } угасают.
