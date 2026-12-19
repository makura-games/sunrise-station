slime-bluespace-radio-potion-applied = { $name } теперь может пользоваться радиосвязью.
slime-scanner-report = Имя: [Bold]{ $name }[/Bold]
    Вид: [Bold]{ $kind }[/Bold]
    Тир: [Bold]{ $tier }[/Bold]
    Здоровье: [Bold]{ $health }[/Bold]
    Сытость: [Bold]{ $nutrition } / { $max-nutrition }[/Bold]
    Шанс мутации: [Bold]{ $mutation-chance }[/Bold]
    Возможные мутации: [Bold]{ $mutations }[/Bold]
slime-scanner-health-unknown = неизвестно
slime-scanner-split-default = { $name } (без мутации)
slime-analyzer-title = Анализатор слаймов
slime-analyzer-no-data = Нет данных для анализа
slime-analyzer-health-label = ЗДОРОВЬЕ
slime-analyzer-nutrition-label = СЫТОСТЬ
slime-analyzer-mutation-label = ВЕРОЯТНОСТЬ МУТАЦИИ
slime-analyzer-split-label = ДЕЛЕНИЕ
slime-analyzer-extract-label = ЭКСТРАКТ
slime-analyzer-possible-mutations-label = ВОЗМОЖНЫЕ ПОТОМКИ
slime-analyzer-tier = ТИР { $tier }
slime-analyzer-tier-short = Т{ $tier }
slime-analyzer-unknown = неизвестно
slime-analyzer-nutrition-value = { $current } / { $maximum }
slime-analyzer-mutation-value = Базовый { $base }; модификатор { $modifier }; итоговый { $total }
slime-analyzer-split-disabled = Деление недоступно
slime-analyzer-split-awaiting-kill = Ожидает полного убийства добычи
slime-analyzer-split-countdown = До деления: { $time }
slime-analyzer-split-ready = Готов к делению
slime-analyzer-extract-value = { $extract }; дополнительные экстракты от стероида: +{ $bonus }
slime-analyzer-extract-value-no-bonus = { $extract }; бонус стероидов отсутствует

slime-mutation-potion-applied = { $name }: шанс мутации теперь { NUMBER($chance, maximumFractionDigits: 1) }%.
slime-stabilizer-potion-applied = { $name }: шанс мутации теперь { NUMBER($chance, maximumFractionDigits: 1) }%.
slime-steroid-potion-applied = После обработки { $name } будет давать { $count } { $count ->
    [one] дополнительный экстракт
    [few] дополнительных экстракта
   *[other] дополнительных экстрактов
}.
slime-extract-enhancer-potion-applied = У { $name } теперь { $count } { $count ->
    [one] применение
    [few] применения
   *[other] применений
}.
slime-speed-potion-applied = Модификаторы скорости { $name }: ходьба — { NUMBER($walk, maximumFractionDigits: 2) }, бег — { NUMBER($sprint, maximumFractionDigits: 2) }.
comp-gender-change-potion-neuter = средний
comp-gender-change-potion-epicene = смешанный
comp-gender-change-potion-female = женский
comp-gender-change-potion-male = мужской
comp-gender-change-potion-category = Смена пола
comp-gender-change-potion-neuter-set = Установить средний пол
comp-gender-change-potion-neuter-set-already = Уже установлен средний пол
comp-gender-change-potion-epicene-set = Установить смешанный пол
comp-gender-change-potion-epicene-set-already = Уже установлен смешанный пол
comp-gender-change-potion-female-set = Установить женский пол
comp-gender-change-potion-female-set-already = Уже установлен женский пол
comp-gender-change-potion-male-set = Установить мужской пол
comp-gender-change-potion-male-set-already = Уже установлен мужской пол
slime-gender-potion-select-first = Сначала выберите пол.
slime-gender-potion-already-set = У цели уже установлен пол: { $gender }.
slime-gender-potion-set = Пол цели изменён на: { $gender }.
slime-name-potion-renamed-other = { $old-name } теперь зовётся { $new-name }.
slime-name-potion-renamed-self = Теперь вас зовут { $name }.
slime-fireproof-potion-already-max = Защита от огня и жара уже максимальна.
slime-fireproof-potion-applied = Зелье огнестойкости применено. Осталось { $uses } { $uses ->
    [one] применение
    [few] применения
   *[other] применений
}.
slime-camera-tagger-connected = Камера подключена к ксенобиологической сети.

slime-mutation-potion-max-chance = У { $name } уже максимальный шанс мутации.
slime-stabilizer-potion-min-chance = Стабилизатор не сможет уменьшить итоговый шанс мутации у { $name }.
