# Передача работы по боевым искусствам Sunrise

30.12.2026 · ветка `disarmplusgrab` · HEAD `abeec73fb7603a099235a14b54833141a6141737` («этап 7»).

Все изменения находятся в рабочем дереве, коммитов и индексации не было. Начало ревью — `aef0863709eb21e20cb075b394f9974c40e803e1` включительно. Более ранний код пользователь просил сохранить. Для проверки незакоммиченных изменений использовать `git status --short` и `git diff`. Новый файл локализации в каждой из двух папок пока untracked. Старый `MARTIAL_ARTS_REVIEW_1-7.md` остался от предыдущей сессии, его выводы предшествуют исправлениям.

## Первая задача новой сессии

**Воспроизвести расхождение урона в MartialExecutorTest и добиться прохождения без пропусков.** Сначала прочитать AGENTS.md, .agents/TESTING.md и профильные скиллы ss14-tests-authoring, ss14-tests-poolmanager, ss14-ecs-systems. Проверить локальный лог `$env:TEMP/bi-diag.log` по строкам `Martial test:`, `Expected:`, `But was:`. В MartialExecutorTest.cs временно добавлен TearDown PrintFailure, поскольку GameTest.DoTeardown при ошибке вызывает DisposeAsync, а предупреждение «Test was dirty-disposed» маскирует исходный assert как пропуск. Удалить временный вывод после диагностики.

В отдельном прогоне LateKnowledgeLossKeepsPartialResultAndNeverRepeatsSuccessfulPart получил 7.4000001 вместо 5. BranchRunsOneSetAndSkipsUnavailableOptionalEffect при отдельном прогоне класса прошёл. Проверить исходный урон цели перед действием, реальную дельту от DamageChangedEvent, модификаторы MobHuman и фактическую дисперсию при повторном использовании пары. Причина ещё не установлена. Сравнить одиночный запуск и оба класса вместе. Сохранить проверки однократного списания стоимости и повторного ActionId, не ослаблять ожидания ради зелёного результата.

## Состояние проверок

- Последний отдельный прогон MartialExecutorTest — 11 из 13, 2 пропуска. В LateKnowledgeLossKeepsPartialResultAndNeverRepeatsSuccessfulPart и RepeatedActionDoesNotRepeatDamageOrCost одинаковая ошибка, оба получили 7.4000001 урона вместо 5. Лог — `$env:TEMP/bi-diag.log`.
- Content.YAMLLinter собран. Запущенный линтер остановлен при передаче работы до получения результата. Требуется повторный запуск. Запущенные процессы завершены.

- DebugOpt-сборка Content.IntegrationTests вместе с клиентом, сервером и Shared прошла с предупреждениями, 0 ошибок. После неё изменены только комментарии маркеров и временный вывод теста. Диагностическая сборка тестов с --no-dependencies прошла. В конце повторить полную сборку.
- Два совместных прогона MartialComboTest и MartialExecutorTest дали 41 из 44, 3 пропуска. Лог второго — `$env:TEMP/bi-finaltest.log`. Пропущены BranchRunsOneSetAndSkipsUnavailableOptionalEffect, LateKnowledgeLossKeepsPartialResultAndNeverRepeatsSuccessfulPart и RepeatedActionDoesNotRepeatDamageOrCost. Это не зелёный результат.
- Новые тесты сброса серии при смерти, Dead внутри All, ValidateAllMartialMoves, возврата предмета и истечения статуса дзюдо прошли. Полная suite и удалённый CI не проверены.
- `git diff --check` и локальная сверка покрытия строк маркерами в файлах ветки прошли. Проверить итоговый diff перед коммитом.

Команды для повторной проверки из корня, последовательно, с одним рабочим потоком NUnit:

```powershell
dotnet build Content.IntegrationTests/Content.IntegrationTests.csproj -c DebugOpt --no-restore
dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj -c DebugOpt --no-build --logger "console;verbosity=detailed" --filter "FullyQualifiedName~MartialComboTest|FullyQualifiedName~MartialExecutorTest" -- NUnit.NumberOfTestWorkers=1
dotnet build Content.YAMLLinter/Content.YAMLLinter.csproj -c DebugOpt --no-restore
dotnet run --project Content.YAMLLinter/Content.YAMLLinter.csproj -c DebugOpt --no-build
```

## Что внесено

- **Валидация.** MartialMovePrototype.Validate и MartialStep.Validate возвращают отдельные ошибки с ID, Step[i], полем и значением. Убрана материализация списка приёмов. SharedMartialPrototypeSystem разделён на проверки каталога, правил, школ, сущностей и графа эффектов. Ограничены длительности, стоимость выносливости учитывается в лимите 256 операций. В MartialComboTest добавлен Assert.Multiple.
- **Исполнитель.** В MartialExecutorSystem, .Plan и .Operations подготовка и применение зарегистрированы по типам, применение проходит через направленные события. Косметика не определяет успех операции. Проверяется существование владельца до создания статуса, список очищается при снятии и завершении компонента. Передача проверяет возможность подбора и при позднем отказе пытается вернуть предмет исходному владельцу. Если обе руки владельца тоже заняты или он удалён, возврат не гарантирован.
- **Дзюдо.** moves.yml использует MartialApplyStatus со статусом SunriseJudoSlowStatus из Modifiers/judo.yml. Сохранено замедление ходьбы и бега до 50% на 5 секунд. Общий MartialApplyModifier по-прежнему не реализован.
- **Звук и попапы.** PlayPredicted с null не исключает атакующего из серверной рассылки. В этой версии движка PopupPredicted устарел и делегирует PopupEntity без фильтра. Выбор приёма остаётся серверным, мгновенное предсказание результата клиентом не реализовано.
- **Маркеры и локализация.** Обновлены InteractionPopupSystem, SleepingSystem, DisarmAttackEvent и обе системы melee. В Resources/Locale/en-US/_Sunrise и ru-RU/_sunrise martial-arts.ftl переименован в martial_arts.ftl. Ссылки обновлены в существующем README.

## Где остановились

- **MartialComboSystem и MartialRuntimeComponent.** Общая проверка Dead и вложенных All применяется при выборе и ожидании. SuspendedStyle позволяет сохранить историю при отключённом Death до возвращения той же школы. Ожидание отменяется при выходе из Alive. Дополнительно проверить переход Alive → Critical → Dead → Alive, смену источника во время смерти и истечение окна. Более широкий рефакторинг TryMatch не выполнялся.
- **SharedGrabSystem.Protection.cs.** Файл полностью предшествует aef0863709. Пользователь явно отверг исключение и подтвердил «Нет, оставить ранее проверенную защиту без изменений». Файл не менялся. Не возвращаться к правкам подписок без новой инструкции.
- После диагностики повторить профильные тесты, проверить YAML/FTL и итоговую сборку. Не утверждать, что весь pre-merge прошёл, без фактических результатов.
