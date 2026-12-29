ent-SunriseInstantCamera = polaroid
    .desc = Prints a photograph after every shot. Takes ten shots per film cartridge.
ent-SunriseTravelCamera = { ent-SunriseInstantCamera }
    .desc = { ent-SunriseInstantCamera.desc }
ent-SunriseCameraFilm = instant film cartridge
    .desc = Ten exposures. Use it on an empty polaroid.
ent-SunrisePhotograph = instant photograph
    .desc = A small photograph in a black frame.
sunrise-camera-remaining = Shots left: { $count }
sunrise-camera-status-shots = Shots: [color=fuchsia]{ $current }/{ $max }[/color]
sunrise-camera-not-empty = Finish the current film first.
sunrise-camera-loaded = New film loaded.
