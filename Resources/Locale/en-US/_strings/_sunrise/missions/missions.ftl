sunrise-missions-ui-title = Mission Board
sunrise-missions-ui-footer = Check your air supply and the time left before you leave.

sunrise-missions-ui-status-offers = The station runs one mission at a time. Once you choose, the other offers disappear.
sunrise-missions-ui-status-active = A mission is under way. Its targets are marked on station maps.
sunrise-missions-ui-status-cooldown = New offers will arrive in { $time }.
sunrise-missions-ui-status-empty = No suitable targets yet, the search goes on.
sunrise-missions-ui-status-evacuation = Evacuation is close. There will be no new missions this shift.
sunrise-missions-ui-status-no-planet = The station is not on a planet, there is nowhere to go.

sunrise-missions-ui-targets = Targets done
sunrise-missions-ui-time-left = Time left

sunrise-missions-ui-crew = [color=darkgray]Bring along:[/color] { $crew }
sunrise-missions-ui-sites = [color=darkgray]Where:[/color] { $sites }
sunrise-missions-ui-site = { $distance } m, { $direction }
sunrise-missions-ui-time-limit = [color=darkgray]Time limit:[/color] { $minutes } { $minutes ->
        [one] minute
       *[other] minutes
    }
sunrise-missions-ui-reward = [color=darkgray]Station reward:[/color] { $reward }
sunrise-missions-ui-tickets = [color=darkgray]Each participant:[/color] { $tickets } { $tickets ->
        [one] ticket
       *[other] tickets
    }
sunrise-missions-ui-accept = Accept mission
sunrise-missions-ui-accept-confirm = Are you sure?

sunrise-missions-popup-no-access = You are not allowed to accept missions!
sunrise-missions-popup-unavailable = This mission is no longer available.

sunrise-missions-radio-offers = New offers have arrived on the mission board.

sunrise-missions-announcement-accepted =
    { $minutes ->
        [0] The crew has taken on the mission "{ $mission }". Its targets are marked on station maps.
       *[other] The crew has taken on the mission "{ $mission }". Its targets are marked on station maps, time limit { $minutes } min.
    }
sunrise-missions-announcement-completed = Mission "{ $mission }" is complete. The rewards are with the station and with everyone who reached the target and survived.
sunrise-missions-announcement-failed = Mission "{ $mission }" has failed. The station lost nothing, and new offers will arrive on the board soon.

sunrise-missions-target-activated = The indicator is [color=green]steady[/color]: everything is tuned.
sunrise-missions-target-needs-tool = It needs tuning. A [color=cyan]{ $tool }[/color] will do.
sunrise-missions-target-needs-hand = It needs tuning. [color=cyan]Bare hands[/color] are enough.
