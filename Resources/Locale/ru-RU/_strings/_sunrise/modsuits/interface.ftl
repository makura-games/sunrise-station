# Костюм
modsuit-ui-state-inactive = Выключен
modsuit-ui-state-sealing = Герметизация…
modsuit-ui-state-active = Включён
modsuit-ui-state-unsealing = Разгерметизация…
modsuit-ui-deploy = Разложить
modsuit-ui-retract = Сложить
modsuit-ui-activate = Включить
modsuit-ui-deactivate = Выключить

# Детали
modsuit-ui-part-retracted = { CAPITALIZE($part) }: в блоке управления
modsuit-ui-part-deployed = { CAPITALIZE($part) }: на владельце, без герметизации
modsuit-ui-part-sealed = { CAPITALIZE($part) }: на владельце, герметично
modsuit-ui-part-lost = Деталь утрачена

# Питание
modsuit-ui-insert-core = Нет ядра. Возьмите его в руку и нажмите, чтобы вставить.
modsuit-ui-insert-battery = Нет батареи. Возьмите её в руку и нажмите, чтобы вставить.
modsuit-ui-power-eject = { CAPITALIZE($item) }. Нажмите, чтобы извлечь.
modsuit-ui-charge = Заряд { $percent }%
modsuit-ui-charge-infinite = Заряд бесконечен
modsuit-ui-draw = Расход { POWERWATTS($draw) }
modsuit-ui-time-left = Хватит на { $time }

# Модули
modsuit-ui-modules = Модули
modsuit-ui-complexity = Сложность { $used } / { $max }
modsuit-ui-install = Установить { $module }
modsuit-ui-module-hint = Нажмите на модуль, чтобы управлять им. Чтобы установить новый, возьмите его в руку и нажмите на ячейку с плюсом.
modsuit-ui-module-name = { CAPITALIZE($module) }
modsuit-ui-module-status = { $type }, { $status }
modsuit-ui-module-type-passive = Постоянный
modsuit-ui-module-type-toggle = Переключаемый
modsuit-ui-module-type-usable = Разовый
modsuit-ui-module-type-tool = Инструмент
modsuit-ui-module-working = работает
modsuit-ui-module-ready = готов
modsuit-ui-module-idle = не работает
modsuit-ui-module-complexity = Сложность { $complexity }
modsuit-ui-module-idle-draw = В простое { POWERWATTS($draw) }
modsuit-ui-module-active-draw = В работе { POWERWATTS($draw) }
modsuit-ui-module-use-cost = За применение { POWERJOULES($cost) }
modsuit-ui-module-cooldown = Перезарядка { NATURALFIXED($seconds, 1) } с
modsuit-ui-module-part = Нужна деталь: { $part }
modsuit-ui-module-use = Применить
modsuit-ui-module-enable = Включить
modsuit-ui-module-disable = Выключить
modsuit-ui-module-pin = На панели действий
modsuit-ui-module-eject = Извлечь

# Оповещение
alerts-modsuit-charge-name = Заряд костюма
alerts-modsuit-charge-desc = Сколько энергии осталось у включённого Р.И.Г-а. Когда она кончится, костюм выключится сам.
