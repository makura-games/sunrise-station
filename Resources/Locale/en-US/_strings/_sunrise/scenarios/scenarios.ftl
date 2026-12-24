sunrise-scenario-station-name = Ordinary station
sunrise-scenario-station-description = A regular shift aboard a space station. The map and the game mode are chosen as usual.

sunrise-scenario-lobby-label = Scenario: { $scenario }

sunrise-scenario-vote-title = Scenario of the next round
sunrise-scenario-vote-win = The vote is over! Round scenario: { $scenario }.
sunrise-scenario-vote-tie = It is a tie! Round scenario: { $scenario }.
sunrise-scenario-vote-overridden = The administration has already picked a scenario: { $scenario }. The vote result is ignored.

sunrise-scenario-select-disabled = Scenarios are turned off by the scenario.enabled setting.
sunrise-scenario-select-unknown = Scenario { $id } was not found.
sunrise-scenario-select-no-map = The "{ $scenario }" scenario has no suitable map. Players on the server: { $players }.

sunrise-scenario-replaced-by-map = The map "{ $map }" is not part of the "{ $selected }" scenario. The round will use the "{ $scenario }" scenario.
sunrise-scenario-replaced-no-map = The "{ $selected }" scenario has no suitable map. The round will take place on the ordinary station. Players on the server: { $players }.
sunrise-scenario-start-failed = The round with the "{ $scenario }" scenario did not start. The next one will take place on the ordinary station.

cmd-setscenario-desc = Picks the scenario for the next round or for several rounds in a row.
cmd-setscenario-help = Usage: { $command } <scenario ID> [number of rounds, 1 by default]
cmd-setscenario-success = Selected the "{ $scenario }" scenario. Rounds: { $rounds }.
cmd-setscenario-next-round = The maps of the current round are already loaded, so the choice takes effect from the next one.
cmd-setscenario-forced-map = The round would use the "{ $scenario }" scenario right now: the selected one does not match the forced map or the map list of the game mode.
cmd-setscenario-invalid-rounds = The number of rounds must be a whole number, at least 1.
cmd-setscenario-hint-id = <scenario ID>
cmd-setscenario-hint-rounds = [number of rounds]
