sunrise-missions-ui-title = Доска миссий
sunrise-missions-ui-footer = Перед выходом проверьте баллон и запас времени.

sunrise-missions-ui-status-offers = Станция ведёт одну миссию за раз. Когда вы её выберете, остальные предложения исчезнут.
sunrise-missions-ui-status-active = Миссия идёт. Цели отмечены на картах станции.
sunrise-missions-ui-status-cooldown = Новые предложения появятся через { $time }.
sunrise-missions-ui-status-empty = Подходящих целей пока нет, поиск продолжается.
sunrise-missions-ui-status-evacuation = Скоро эвакуация. Новых миссий до конца смены не будет.
sunrise-missions-ui-status-no-planet = Станция стоит не на планете, выходить некуда.

sunrise-missions-ui-targets = Выполнено целей
sunrise-missions-ui-time-left = Осталось времени

sunrise-missions-ui-crew = [color=darkgray]Кто пригодится:[/color] { $crew }
sunrise-missions-ui-sites = [color=darkgray]Где:[/color] { $sites }
sunrise-missions-ui-site = { $distance } м, { $direction }
sunrise-missions-ui-time-limit = [color=darkgray]Срок:[/color] { $minutes } { $minutes ->
        [one] минута
        [few] минуты
       *[other] минут
    }
sunrise-missions-ui-reward = [color=darkgray]Награда станции:[/color] { $reward }
sunrise-missions-ui-tickets = [color=darkgray]Каждому участнику:[/color] { $tickets } { $tickets ->
        [one] тикет
        [few] тикета
       *[other] тикетов
    }
sunrise-missions-ui-accept = Взять миссию
sunrise-missions-ui-accept-confirm = Точно берёмся?

sunrise-missions-popup-no-access = У вас нет права брать миссии!
sunrise-missions-popup-unavailable = Эту миссию уже нельзя взять.

sunrise-missions-radio-offers = На доске миссий появились новые предложения.

sunrise-missions-announcement-accepted =
    { $minutes ->
        [0] Экипаж взялся за миссию «{ $mission }». Цели отмечены на картах станции.
       *[other] Экипаж взялся за миссию «{ $mission }». Цели отмечены на картах станции. Срок: { $minutes } мин.
    }
sunrise-missions-announcement-completed = Миссия «{ $mission }» выполнена. Награда уже у станции и всех, кто дошёл до цели и выжил.
sunrise-missions-announcement-failed = Миссия «{ $mission }» провалена. Станция ничего не потеряла, скоро на доске появятся новые предложения.

sunrise-missions-target-activated = Индикатор горит [color=green]ровно[/color]: всё настроено.
sunrise-missions-target-needs-tool = Нужна настройка. Подойдёт [color=cyan]{ $tool }[/color].
sunrise-missions-target-needs-hand = Нужна настройка. Справиться можно [color=cyan]голыми руками[/color].
