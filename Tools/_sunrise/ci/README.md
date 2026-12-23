# Автоматические проверки

Сборка проекта, запуск тестов и сбор сведений о времени их выполнения.

[Настройка переменных окружения](how-to-env.md). [Распределение тестов по группам](sharding/README.md).

## Стиль кода

`code_style/check_code_style.py` проверяет в папках форка только строки, изменённые в PR: форматирование C# по `.editorconfig` и правила ast-grep из `.coderabbit/ast-grep/rules`.

По умолчанию замечания не блокируют PR. Чтобы сделать нарушения уровня `error` и форматирования обязательными к исправлению, задайте переменную репозитория `CODE_STYLE_STRICT=true`.

Запуск на своей машине из корня репозитория, изменения должны быть добавлены в git:

```bash
pip install ast-grep-cli==0.51.4
python Tools/_sunrise/ci/code_style/check_code_style.py --base upstream/master
```
