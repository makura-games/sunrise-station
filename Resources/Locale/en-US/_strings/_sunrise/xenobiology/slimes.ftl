slime-bluespace-radio-potion-applied = { $name } can now use radio communications.
slime-scanner-report = Name:	[Bold]{ $name }[/Bold]
    Nutrition:	[Bold]{ $nutrition }[/Bold]
    Mutation chance:	[Bold]{ NUMBER($mutation-chance, maximumFractionDigits: 1) }%[/Bold]
slime-mutation-potion-applied = { $name } now has a { NUMBER($chance, maximumFractionDigits: 1) }% mutation chance.
slime-stabilizer-potion-applied = { $name } now has a { NUMBER($chance, maximumFractionDigits: 1) }% mutation chance.
slime-steroid-potion-applied = { $count ->
    [one] Processing { $name } will produce one extra extract.
   *[other] Processing { $name } will produce { $count } extra extracts.
}
slime-extract-enhancer-potion-applied = { $count ->
    [one] { $name } now has one use remaining.
   *[other] { $name } now has { $count } uses remaining.
}
slime-speed-potion-applied = { $name } speed modifiers are now walk { NUMBER($walk, maximumFractionDigits: 2) }, sprint { NUMBER($sprint, maximumFractionDigits: 2) }.
comp-gender-change-potion-neuter = neuter
comp-gender-change-potion-epicene = epicene
comp-gender-change-potion-female = female
comp-gender-change-potion-male = male
comp-gender-change-potion-category = Change gender
comp-gender-change-potion-neuter-set = Set gender to neuter
comp-gender-change-potion-neuter-set-already = Gender is already neuter
comp-gender-change-potion-epicene-set = Set gender to epicene
comp-gender-change-potion-epicene-set-already = Gender is already epicene
comp-gender-change-potion-female-set = Set gender to female
comp-gender-change-potion-female-set-already = Gender is already female
comp-gender-change-potion-male-set = Set gender to male
comp-gender-change-potion-male-set-already = Gender is already male
slime-gender-potion-select-first = Select a gender first.
slime-gender-potion-already-set = The target already has the { $gender } gender.
slime-gender-potion-set = The target's gender has been set to { $gender }.
slime-name-potion-renamed-other = { $old-name } is now named { $new-name }.
slime-name-potion-renamed-self = You are now named { $name }.
slime-fireproof-potion-already-max = Fire and heat protection is already at maximum.
slime-fireproof-potion-applied = Fireproof potion applied. { $uses } { $uses ->
    [one] use remains
   *[other] uses remain
}.
slime-camera-tagger-connected = Camera connected to the xenobiology network.

slime-mutation-potion-max-chance = { $name } already has the maximum mutation chance.
slime-stabilizer-potion-min-chance = The stabilizer cannot reduce { $name }'s final mutation chance any further.
