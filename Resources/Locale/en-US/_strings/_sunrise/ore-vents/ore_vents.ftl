sunrise-ore-vents-marker = { CAPITALIZE($vent) }
sunrise-ore-vents-discovered = The vent is surveyed and marked on the station maps.

sunrise-ore-vents-examine-hidden = Nobody knows yet what is inside. A [color=cyan]mineral scanner[/color] can survey the vent.
sunrise-ore-vents-examine-ores = Inside: [color=cyan]{ $ores }[/color].
sunrise-ore-vents-examine-needs-scanner = A drone can open it. Call one with a [color=cyan]mineral scanner[/color].
sunrise-ore-vents-examine-needs-rig = It is too big for a drone and takes a [color=cyan]drilling rig[/color].
sunrise-ore-vents-examine-defending = Drilling is under way, and [color=orange]the noise draws the local beasts[/color].
sunrise-ore-vents-examine-tapped = The vent is open, [color=green]ore pours into the box next to it on its own[/color].

sunrise-ore-vents-busy = The drilling is already under way!
sunrise-ore-vents-already-tapped = This vent is already open.
sunrise-ore-vents-cooldown =
    The vent has caved in and the rock is still settling. Wait { $seconds } { $seconds ->
        [one] second
       *[other] seconds
    }.
sunrise-ore-vents-needs-rig = This vent is too big for a drone, it takes a drilling rig!
sunrise-ore-vents-failed = The drilling has failed, the vent has caved in!

sunrise-ore-vents-rig-no-vent = The rig must be anchored on an ore vent!
sunrise-ore-vents-rig-broken = The rig is broken, repair it first!
sunrise-ore-vents-rig-unpowered = The rig has no power!
sunrise-ore-vents-rig-power-lost =
    The rig has lost power! Restore it within { $seconds } { $seconds ->
        [one] second
       *[other] seconds
    }!
sunrise-ore-vents-rig-examine-integrity = Integrity: [color=cyan]{ $percent }%[/color].

sunrise-ore-vents-start = Drilling has started: { $vent }. The noise draws every beast around, the rig needs defenders! The place is marked on the station maps.
sunrise-ore-vents-tapped = The { $vent } is open. Until the end of the shift it will keep filling the box next to it with ore.
