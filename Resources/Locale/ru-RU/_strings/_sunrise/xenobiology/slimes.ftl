slime-bluespace-radio-potion-applied = { $name } теперь может пользоваться радиосвязью.
slime-scanner-report = Имя:	[Bold]{ $name }[/Bold]
    Питание:	[Bold]{ $nutrition }[/Bold]
    Шанс мутации:	[Bold]{ NUMBER($mutation-chance, maximumFractionDigits: 1) }%[/Bold]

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
