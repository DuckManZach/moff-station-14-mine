verb-categories-surgery = Surgery

surgery-verb-start = { CAPITALIZE($procedure) }
surgery-verb-treat = { CAPITALIZE($procedure) } ({ $wound })
surgery-verb-cancel = Cancel { $procedure }

surgery-procedure-started = You begin { $procedure } on { THE($part) }.
surgery-procedure-cancelled = You stop { $procedure } on { THE($part) }.
surgery-procedure-done = You finish { $procedure }.
surgery-procedure-failed = You botch { $procedure }!
surgery-wound-gone = The wound you were treating is gone.
surgery-wound-blocked = The wound you were treating was given a better treatment in the meantime.
surgery-cavity-full = There's already something in the cavity.
surgery-cavity-empty = There's nothing in the cavity.

surgery-examine-procedure = [bold]{ CAPITALIZE($part) }: { $procedure }[/bold]
surgery-examine-treatment = [bold]{ CAPITALIZE($part) }: { $procedure } of { THE($wound) }[/bold]
surgery-examine-step-done = [color=green]✔[/color] { $step }
surgery-examine-step-todo = { $remaining ->
    [1] ☐ { $step }
    *[other] ☐ { $step } ({ $remaining } left)
}

surgery-procedure-brute-general = general brute treatment
surgery-procedure-bruise = bruise treatment
surgery-procedure-cut = cut treatment
surgery-procedure-puncture = puncture treatment
surgery-procedure-burn-general = general burn treatment
surgery-procedure-heat = heat burn treatment
surgery-procedure-cold = frostbite treatment
surgery-procedure-shock = electrical burn treatment
surgery-procedure-caustic = chemical burn treatment
surgery-procedure-fracture = fracture repair
surgery-procedure-cut-tendon = tendon repair
surgery-procedure-arterial-bleeding = arterial repair
surgery-procedure-cavity-insert = cavity item insertion
surgery-procedure-cavity-remove = cavity item removal
surgery-procedure-close-rib-cage = rib cage closure
surgery-procedure-close-incision = incision closure

surgery-step-tool = { $quality } tool
surgery-step-consumable = { $stack }
surgery-step-insert = a { $sizes } item
surgery-step-insert-any = an item
