shipyard-console-title = Shipyard
shipyard-console-account-label = Account:
shipyard-console-account-name-format = [bold][color={$color}]{$name}[/color][/bold]
shipyard-console-balance-label = Credits:
shipyard-console-credits-amount = ${$amount}
shipyard-console-current-label = Linked shuttle:
shipyard-console-vessels-label = Available shuttles
shipyard-console-no-account = Account unavailable
shipyard-console-no-shuttle = No shuttle linked
shipyard-console-price = ${$value}
shipyard-console-sell-value = Return: ${$value}
shipyard-console-purchase-button = Purchase
shipyard-console-sell-button = Sell shuttle
shipyard-console-purchase-success = Shuttle purchased and deployed.
shipyard-console-sell-success = Shuttle sold back to the shipyard.
shipyard-console-sale-queued = Sale order accepted for {$ship}. The shuttle will be removed in {$delay} seconds.
shipyard-console-action-pending = Another shipyard operation is already in progress.
shipyard-console-unavailable = The shipyard console is unavailable.
shipyard-console-broken = The shipyard console is damaged and must be repaired with a welder.
shipyard-console-access-denied = You do not have access to this shipyard console.
shipyard-console-invalid-cash = This item is not valid cash.
shipyard-console-station-not-found = This console is not linked to a station.
shipyard-console-account-not-found = The configured station account is unavailable.
shipyard-console-account-limit-reached = The configured station account cannot hold any more credits.
shipyard-console-transaction-failed = The bank transaction could not be completed.
shipyard-console-refund-failed = The purchase was cancelled, but its automatic refund failed. Contact an administrator.
shipyard-console-insufficient-funds = Insufficient funds. Required: {$cost} credits.
shipyard-console-invalid-vessel = The selected shuttle is not available at this console.
shipyard-console-load-failed = The shuttle could not be deployed.
shipyard-console-docking-failed = No safe deployment point could be found for the shuttle.
shipyard-console-sell-first = Sell the shuttle currently linked to this console first.
shipyard-console-shuttle-occupied = The shuttle must be empty before it can be sold. Sentient organisms detected: {$count}.
shipyard-console-shuttle-too-far = The shuttle is more than {$distance} meters from the station.
shipyard-console-unknown-shuttle = unknown shuttle
shipyard-console-purchase-announcement = Shuttle purchase: {$ship} for {$cost} credits.
shipyard-console-sale-announcement = Shuttle sale: {$ship} returned {$refund} credits.
shipyard-console-sale-queued-announcement = Shipyard order: {$ship} sale accepted. Removal in {$delay} seconds.
shipyard-console-sale-cancelled-announcement = Shipyard order: sale of {$ship} cancelled. Reason: {$reason}
shipyard-console-credit-deposit = Deposited {$amount} credits into the shipyard account.
shipyard-console-ticket-account = Shipyard tickets
shipyard-console-ticket-balance-label = Tickets:
shipyard-console-tickets-amount = {$amount} tickets
shipyard-console-ticket-price = {$value} tickets
shipyard-console-ticket-sell-value = Return: {$value} tickets
shipyard-console-ticket-deposit = Deposited {$amount} tickets into the shipyard account.
shipyard-console-insufficient-tickets = Insufficient tickets. Required: {$cost}.
shipyard-console-ticket-purchase-announcement = Shuttle purchase: {$ship} for {$cost} tickets.
shipyard-console-ticket-sale-announcement = Shuttle sale: {$ship} returned {$refund} tickets.

shipyard-vessel-salvage-mining-name = Mining shuttle
shipyard-vessel-salvage-mining-description = A compact shuttle for basic salvage and ore mining.
shipyard-vessel-salvage-asteroidcracker-name = Asteroid Cracker
shipyard-vessel-salvage-asteroidcracker-description = A mining shuttle fitted for breaking through asteroid rock.
shipyard-vessel-salvage-bison-name = Bison
shipyard-vessel-salvage-bison-description = A large salvage shuttle with extensive work space and living quarters.
shipyard-vessel-salvage-chisel-name = Chisel
shipyard-vessel-salvage-chisel-description = A compact shuttle built for cutting into derelicts and asteroid rock.
shipyard-vessel-salvage-expeditioneer-name = Expeditioneer
shipyard-vessel-salvage-expeditioneer-description = An expedition shuttle with storage and equipment for long salvage runs.
shipyard-vessel-salvage-nomad-name = Nomad
shipyard-vessel-salvage-nomad-description = A versatile salvage shuttle with a mounted kinetic gun.
shipyard-vessel-salvage-oredozer-name = Oredozer
shipyard-vessel-salvage-oredozer-description = A large mining shuttle equipped with heavy salvage tools and weapons.
shipyard-vessel-salvage-pickaxe-name = Pickaxe
shipyard-vessel-salvage-pickaxe-description = A compact shuttle for drilling and collecting asteroid resources.
shipyard-vessel-salvage-siera-name = Siera
shipyard-vessel-salvage-siera-description = A salvage shuttle equipped with a shotgun for dangerous derelicts.
shipyard-vessel-security-patrol-name = Security patrol shuttle
shipyard-vessel-security-patrol-description = A patrol shuttle equipped for routine station security.
shipyard-vessel-security-avangard-name = Avangard
shipyard-vessel-security-avangard-description = A heavily equipped security shuttle with a laser carbine and a shuttle cannon.
shipyard-vessel-security-arrow-name = Arrow
shipyard-vessel-security-arrow-description = A security shuttle equipped with weapons and defensive turrets.
shipyard-vessel-security-mosquitt-name = Mosquitt
shipyard-vessel-security-mosquitt-description = A fast security shuttle armed with energy weapons and a compact turret.
shipyard-vessel-security-shitcurity-name = Shitcurity
shipyard-vessel-security-shitcurity-description = A large security shuttle carrying multiple guns and a rocket launcher.
shipyard-vessel-security-stargaze-name = Stargaze
shipyard-vessel-security-stargaze-description = A large patrol shuttle with a shuttle cannon and energy turrets.

shipyard-console-currency-account = Shipyard
shipyard-console-currency-balance-label = Balance:
shipyard-console-currency-amount = {$amount} { $currencyId ->
    [SalvageTicket] { $amount ->
        [one] ticket
        *[other] tickets
    }
    [Doubloon] { $amount ->
        [one] doubloon
        *[other] doubloons
    }
    *[other] {$currency}
    }
shipyard-console-currency-price = { shipyard-console-currency-amount }
shipyard-console-currency-sell-value = Return: { shipyard-console-currency-amount }
shipyard-console-currency-deposit = Deposited {$amount} {$currency} into the shipyard account.
shipyard-console-currency-insufficient = Insufficient {$currency}. Required: {$cost}.
shipyard-console-currency-purchase-announcement = Shuttle purchase: {$ship} for {$cost} {$currency}.
shipyard-console-currency-sale-announcement = Shuttle sale: {$ship} returned {$refund} {$currency}.
shipyard-console-withdraw-button = Withdraw currency
shipyard-console-withdraw-tooltip = Withdraw the available currency, up to one stack.
shipyard-console-sale-commission = Sale commission: {$percent}%
shipyard-console-sale-commission-range = Sale commission: {$minimum}–{$maximum}%
shipyard-console-sale-commission-tooltip = Returns are based on the amount paid, minus commission, and decrease if the shuttle's condition deteriorates.
shipyard-console-discount-tooltip = Regular price: {$price}. This station-wide shipyard discount applies to one purchase.
shipyard-console-discount-reserved = This offer is already reserved by another purchase.
shipyard-console-price-changed = The price has changed. Check the updated offer and try again.
cmd-shipyarddisountreroll-desc = Reroll discounts for all shipyards or the specified console's shipyard.
cmd-shipyarddisountreroll-help = shipyarddisountreroll [all | console UID]. With no arguments, rerolls all shipyards.
cmd-shipyarddisountreroll-hint = all — all shipyards; UID — the selected console's shipyard
cmd-shipyarddisountreroll-hint-all = Reroll discounts for all shipyards
cmd-shipyarddisountreroll-all = Discount pools rerolled: {$count}. Skipped due to pending purchases: {$skipped}.
cmd-shipyarddisountreroll-invalid-entity = Specify a shipyard console UID.
cmd-shipyarddisountreroll-disabled = Discount rolls are disabled for this shipyard.
cmd-shipyarddisountreroll-success = Shipyard discounts rerolled. Offers: {$count}.
