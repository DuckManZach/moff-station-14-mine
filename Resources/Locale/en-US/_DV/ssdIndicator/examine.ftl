ssd-examine-duration = [color=white]SSD for {$time}[/color]
ssd-examine-stage = { $stage ->
    [veryrecent] [color=red]This player disconnected very recently. Please do not steal from them or take other antagonistic actions.[/color]
    [recent] [color=yellow]This player has been gone for a bit, but please don't cryo them yet.[/color]
   *[cryoable] [color=green]This player has been gone for a while, feel free to cryo them.[/color]
}
