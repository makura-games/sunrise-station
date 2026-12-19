gun-selected-mode-examine = Выбран режим огня [color={ $color }]{ $mode }[/color].
gun-fire-rate-examine = Скорострельность [color={ $color }]{ $fireRate }[/color] в секунду.
gun-selector-verb = Изменить на { $mode }
gun-selected-mode = Выбран { $mode }
gun-disabled = Вы не можете использовать оружие!
gun-set-fire-mode-examine = Установлен режим [color=yellow]{ $mode }[/color].
gun-set-fire-mode-popup = Изменено на { $mode }
gun-magazine-whitelist-fail = Это не помещается в оружие!
gun-magazine-fired-empty = Патронов не осталось!
# SelectiveFire
gun-SemiAuto = полуавто
gun-Burst = очередь
gun-FullAuto = авто
# BallisticAmmoProvider
gun-ballistic-cycle = Передернуть
gun-ballistic-cycled = Передёрнуто
gun-ballistic-cycled-empty = Разряжено
gun-ballistic-transfer-invalid = { CAPITALIZE($ammoEntity) } нельзя поместить в { $targetEntity }!
gun-ballistic-transfer-empty = В { CAPITALIZE($entity) } пусто.
gun-ballistic-transfer-target-full = { CAPITALIZE($entity) } уже полностью заряжен.
# CartridgeAmmo
gun-cartridge-spent = Он [color=red]израсходован[/color].
gun-cartridge-unspent = Он [color=lime]не израсходован[/color].
# BatteryAmmoProvider
gun-battery-examine =
    Заряда хватит на [color={ $color }]{ $count }[/color] { $count ->
        [one] выстрел
        [few] выстрела
       *[other] выстрелов
    }.
# CartridgeAmmoProvider
gun-chamber-bolt-ammo = Затвор не закрыт
gun-chamber-bolt = Затвор [color={ $color }]{ $bolt }[/color].
gun-chamber-bolt-closed = Затвор закрыт
gun-chamber-bolt-opened = Затвор открыт
gun-chamber-bolt-close = Закрыть затвор
gun-chamber-bolt-open = Открыть затвор
gun-chamber-bolt-closed-state = открыт
gun-chamber-bolt-open-state = закрыт
gun-chamber-rack = Передёрнуть затвор
# MagazineAmmoProvider
gun-magazine-examine =
    Тут [color={ $color }]{ $count }[/color] { $count ->
        [one] выстрел
        [few] выстрела
       *[other] выстрелов
    }.
# 🌟Starlight - Start🌟
gun-magazine-ammo-type = Содержит [color={ $color }]{ $type }[/color].
gun-magazine-empty = Магазин пуст.

# 🌟Starlight - End🌟

# RevolverAmmoProvider
gun-revolver-empty = Разрядить револьвер
gun-revolver-full = Револьвер полностью заряжен
gun-revolver-insert = Заряжен
gun-revolver-spin = Вращать барабан
gun-revolver-spun = Барабан вращается
gun-speedloader-empty = Спидлоадер пуст
# Sunrise added start - состояние барабана револьвера
gun-revolver-cylinder-open = Открыть барабан
gun-revolver-cylinder-close = Закрыть барабан
gun-revolver-cylinder-opened = Барабан открыт
gun-revolver-cylinder-closed = Барабан закрыт
# Sunrise added end

# GunSpreadModifier
examine-gun-spread-modifier-reduction = Разброс был уменьшен на [color=yellow]{ $percentage }%[/color].
examine-gun-spread-modifier-increase = Разброс был увеличен на [color=yellow]{ $percentage }%[/color].
examine-weapon-dismantle-on-shoot = Оружие может развалиться при выстреле ([color=yellow]{ $chance }%[/color]).
gun-clumsy = Оружие взрывается вам в лицо!
gun-set-fire-mode = Выбран режим { $mode }
gun-alert-level-condition = Слишком низкий станционный код для этого режима стрельбы!
# Sunrise edit - точная формулировка попапа для толстой перчатки и латунного голема
gun-Insulated-gloves = У вас слишком толстые пальцы, чтобы нажать на спуск!
