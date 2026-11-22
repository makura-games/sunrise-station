cmd-skyeffectadd-desc = Starts a sky effect on the specified map.
cmd-skyeffectadd-help =
    Usage: { $command } <mapId> <effect> [durationSeconds]
    Without a duration the effect stays active until skyeffectclear is used.
cmd-skyeffectadd-unknown-effect = Unknown sky effect: { $effect }.
cmd-skyeffectadd-invalid-duration = Invalid duration: { $duration }. Expected a positive number of seconds.
cmd-skyeffectadd-started = Sky effect { $effect } started on map { $mapId } with id { $id }.
cmd-skyeffectadd-hint-map = map id
cmd-skyeffectadd-hint-effect = sky effect
cmd-skyeffectadd-hint-duration = [duration in seconds]

cmd-skyeffectclear-desc = Fades out all sky effects on the specified map.
cmd-skyeffectclear-help = Usage: { $command } <mapId>
cmd-skyeffectclear-cleared = Sky effects on map { $mapId } are fading out.
