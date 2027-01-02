# Автоматические проверки

Сборка проекта, запуск тестов и сбор сведений о времени их выполнения.

[Настройка переменных окружения](how-to-env.md). [Распределение тестов по группам](sharding/README.md).

## Проверки PR

Скрипты в `code_style/` комментируют PR, но не блокируют его. Чтобы замечания уровня `error` стали обязательными, задайте переменную репозитория `CODE_STYLE_STRICT=true`.

| Скрипт | Что смотрит |
| --- | --- |
| `check_code_style.py` | Изменённые строки в папках форка: форматирование C# по `.editorconfig`, правила из `.coderabbit/ast-grep/rules`, размер классов `xaml.cs` |
| `check_unused.py` | Новый код форка, которым никто не пользуется: события без подписчиков, `DataField`, которые код не читает, методы без вызовов |
| `check_locale.py` | Локализация: ключи из кода существуют, новые строки лежат в своей папке, есть на обоих языках и где-то используются, у новых предметов форка есть русское имя, в русских FTL нет маркеров |
| `check_pr.py` | PR целиком: версия движка, маркеры правок в ванильных файлах, строки, которые Wizden уже изменил |
| `check_open_prs.py` | Запускает `check_pr.py`, `check_code_style.py`, `check_unused.py` и `check_locale.py` по всем открытым PR и собирает одну таблицу |
| `check_build_warnings.py` | Предупреждения компилятора и анализаторов движка, неиспользуемые `using` в изменённых строках. Запускается в Build & Test Debug после сборки |
| `comment_findings.py` | Собирает замечания всех проверок в один комментарий в PR |

### Комментарий в PR

Появляется, когда у PR есть замечания, и обновляется после каждой проверки: сначала стиль и маркеры, в конце предупреждения сборки. Когда всё исправлено, комментарий это сообщает. Повторных уведомлений нет, в Discord он не попадает: комментарии ботов там отсеиваются.

У запуска из форка нет прав на запись, поэтому проверки только сохраняют замечания в артефакт `pr-findings`, а комментарий публикует `sunrise-pr-comment.yml` из `master`. Содержимому артефакта он не доверяет: ссылки и упоминания из текста замечаний не работают.

Посмотреть комментарий, не публикуя его. Нужен [GitHub CLI](https://cli.github.com):

```bash
python Tools/_sunrise/ci/code_style/comment_findings.py --repository makura-games/sunrise-station --head <владелец>:<ветка> --sha <последний коммит> --print
```

### Запуск на своей машине

Перед отправкой PR. Находит то, что компилируется, но роняет игру при запуске: дубли подписок и код, запрещённый песочницей клиента. В CI отдельно не запускается, там с этим падают тесты:

```bash
dotnet build Content.Client/Content.Client.csproj -clp:ErrorsOnly
dotnet run Tools/_sunrise/check_startup.cs
```

Предупреждения сборки только в своих строках. Без `--no-incremental` компилятор молчит о проектах, которые не пересобирал, а неиспользуемые `using` включает `build_warnings.targets`:

```bash
dotnet build Content.Server/Content.Server.csproj --no-incremental -clp:ErrorsOnly "-flp:logfile=build.log;warningsonly;encoding=utf-8" "-p:CustomAfterMicrosoftCommonTargets=$PWD/Tools/_sunrise/ci/code_style/build_warnings.targets"
python Tools/_sunrise/ci/code_style/check_build_warnings.py --log build.log --base upstream/master
```

Свои изменения, добавленные в git:

```bash
pip install ast-grep-cli==0.51.4
python Tools/_sunrise/ci/code_style/check_code_style.py --base upstream/master
python Tools/_sunrise/ci/code_style/check_unused.py --base upstream/master
python Tools/_sunrise/ci/code_style/check_locale.py --base upstream/master --wizden wizden/master
python Tools/_sunrise/ci/code_style/check_pr.py --base upstream/master --wizden wizden/master
```

Чужие PR в `master`. Ветки PR скрипт не меняет, код из них не запускает. Проверяет и PR с конфликтом, в них GitHub проверки не запускает. Без `--pr` берёт все открытые PR, в таблице сверху те, которые уже можно смотреть:

```bash
git fetch wizden master
python Tools/_sunrise/ci/code_style/check_open_prs.py --pr <номер> <номер>
python Tools/_sunrise/ci/code_style/check_open_prs.py --output open-prs.md
```

То же на GitHub: Actions, `Check Open PRs`, `Run workflow`. Таблица появится в сводке запуска.

### Как добавить проверку

Проверка нужна, если ошибка встречалась хотя бы дважды и видна по диффу без понимания логики. То, что уже ловят компилятор, анализаторы движка, YAML-линтер или SandboxTest, повторять не нужно.

1. Ошибка видна в одном файле: правило ast-grep в `.coderabbit/ast-grep/rules` и примеры в `code_style/rule_tests`. Его увидит и CI, и CodeRabbit. Текст `message` пишите по-русски: он попадёт в комментарий.
2. Нужна история или несколько файлов: функция в `check_pr.py`, для локализации в `check_locale.py`, и сценарий в тесте рядом.
3. Прогоните проверку на открытых PR: `check_open_prs.py`. Если больше трети срабатываний ложные, сузьте её. Код с ложным срабатыванием добавьте в `valid` теста.

```bash
ast-grep test --config Tools/_sunrise/ci/code_style/sgconfig.yml --skip-snapshot-tests
python -m unittest discover -s Tools/_sunrise/ci/code_style
```
