defect-name-like-new = { GENDER($entity) ->
    [male] почти новый
    [female] почти новая
    [neuter] почти новое
   *[epicene] почти новые
} { $entity }
defect-name-used = { GENDER($entity) ->
    [male] вторичка
    [female] вторичка
    [neuter] вторичка
   *[epicene] вторичка
} { $entity }
defect-name-worn = { GENDER($entity) ->
    [male] изношенный
    [female] изношенная
    [neuter] изношенное
   *[epicene] изношенные
} { $entity }
defect-name-rusty = { GENDER($entity) ->
    [male] ржавый
    [female] ржавая
    [neuter] ржавое
   *[epicene] ржавые
} { $entity }
defect-description-with-labels = { $description }
    .defects = Неисправности: { $labels }.
defect-label-faulty-discharge-capacitor = неисправный разрядный конденсатор
defect-label-weak-power-cell = слабая батарея
defect-label-corroded-fuse = окисленный предохранитель
defect-label-degraded-filler = испорченный наполнитель
defect-label-faulty-power-connector = неисправный разъём питания
defect-label-warped-barrel = погнутый ствол
defect-label-missing-handle = нет рукоятки
defect-label-broken-safety = сломанный предохранитель
defect-label-bent-switch = погнутый переключатель
defect-label-cracked-chamber = треснувший патронник
defect-label-damaged-bolt = повреждённый затвор
defect-label-weak-recoil-spring = ослабленная возвратная пружина
defect-label-erratic-trigger-group = неисправный ударно-спусковой механизм
defect-label-failing-charge-coil = неисправная катушка зарядки
defect-label-corroded-contacts = окисленные контакты
defect-label-degraded-authentication-chip = повреждённый чип аутентификации
defect-label-sluggish-detonator-circuit = замедленная цепь детонатора
