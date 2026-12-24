# Suit
modsuit-ui-state-inactive = Offline
modsuit-ui-state-sealing = Sealing…
modsuit-ui-state-active = Online
modsuit-ui-state-unsealing = Unsealing…
modsuit-ui-deploy = Deploy
modsuit-ui-retract = Retract
modsuit-ui-activate = Activate
modsuit-ui-deactivate = Deactivate

# Parts
modsuit-ui-part-retracted = { CAPITALIZE($part) }: inside the control unit
modsuit-ui-part-deployed = { CAPITALIZE($part) }: worn, not sealed
modsuit-ui-part-sealed = { CAPITALIZE($part) }: worn and sealed
modsuit-ui-part-lost = The part is lost

# Power
modsuit-ui-insert-core = No core. Take one in hand and press to insert it.
modsuit-ui-insert-battery = No power cell. Take one in hand and press to insert it.
modsuit-ui-power-eject = { CAPITALIZE($item) }. Press to eject.
modsuit-ui-charge = Charge { $percent }%
modsuit-ui-charge-infinite = Endless charge
modsuit-ui-draw = Draw { POWERWATTS($draw) }
modsuit-ui-time-left = Lasts for { $time }

# Modules
modsuit-ui-modules = Modules
modsuit-ui-complexity = Complexity { $used } / { $max }
modsuit-ui-install = Install { THE($module) }
modsuit-ui-module-hint = Press a module to control it. To install a new one, take it in hand and press the cell with a plus.
modsuit-ui-module-name = { CAPITALIZE($module) }
modsuit-ui-module-status = { $type }, { $status }
modsuit-ui-module-type-passive = Passive
modsuit-ui-module-type-toggle = Toggled
modsuit-ui-module-type-usable = Single use
modsuit-ui-module-type-tool = Tool
modsuit-ui-module-working = working
modsuit-ui-module-ready = ready
modsuit-ui-module-idle = not working
modsuit-ui-module-complexity = Complexity { $complexity }
modsuit-ui-module-idle-draw = Idle { POWERWATTS($draw) }
modsuit-ui-module-active-draw = Active { POWERWATTS($draw) }
modsuit-ui-module-use-cost = Per use { POWERJOULES($cost) }
modsuit-ui-module-cooldown = Cooldown { NATURALFIXED($seconds, 1) } s
modsuit-ui-module-part = Needs { $part }
modsuit-ui-module-use = Use
modsuit-ui-module-enable = Enable
modsuit-ui-module-disable = Disable
modsuit-ui-module-pin = On action bar
modsuit-ui-module-eject = Eject

# Alert
alerts-modsuit-charge-name = Suit charge
alerts-modsuit-charge-desc = How much power your active modsuit has left. When it runs out, the suit turns itself off.
