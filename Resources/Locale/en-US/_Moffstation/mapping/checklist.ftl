map-editor-tab-checklist = Checklist

map-editor-hotkey-rooms = Rooms

map-editor-checklist-station = Station
map-editor-checklist-evac-shuttle = Evac shuttle
map-editor-checklist-cargo-shuttle = Cargo shuttle
map-editor-checklist-shuttle = Shuttle
map-editor-checklist-central-command = Central Command
map-editor-checklist-other = Other

map-editor-checklist-kind = Kind:
map-editor-checklist-map = Map:
map-editor-checklist-map-auto = Same file
map-editor-checklist-players = Players
map-editor-checklist-jobs = Job slots
map-editor-checklist-jobs-hint = Leave a field empty to use the number from the map.
map-editor-checklist-from-map = From map
map-editor-checklist-check = Check {$grid}
map-editor-checklist-no-permission = You need the Mapping admin flag for this.
map-editor-checklist-checking = Checking...
map-editor-checklist-rooms = Show rooms
map-editor-checklist-fix = Fix
map-editor-checklist-no-map = no map prototype
map-editor-checklist-summary = {$map}, {$players ->
    [one] {$players} player
   *[other] {$players} players
}. {$problems ->
    [0] Nothing wrong
    [one] {$problems} problem
   *[other] {$problems} problems
}{$warnings ->
    [0] {""}
    [one] , {$warnings} warning
   *[other] , {$warnings} warnings
}
map-editor-checklist-section-good = ✓ {$name}
map-editor-checklist-section = {$name} ({$count})
map-editor-checklist-problem = {$count ->
    [one] {$text}
   *[other] {$text} (×{$count})
}
map-editor-checklist-warning = {$count ->
    [one] {$text} (warning)
   *[other] {$text} (×{$count}, warning)
}
map-editor-checklist-go-to = {$text}

    Press to go there, and again for the next one.

map-editor-room-unknown = Unknown room: no beacon, and its doors don't say
map-editor-room-open-to-space = Open to space
map-editor-room-wall = Wall
map-editor-room-doorway = Doorway
map-editor-room-space = Space

map-editor-check-rooms = Expected rooms
map-editor-check-grid = Expected items
map-editor-check-missing = {$item}: {$found} of {$needed}
map-editor-check-door-public = {$door}: anyone can open it
map-editor-check-door-access = {$door}: opens for people who don't belong here

map-editor-check-initialized-name = Not initialized
map-editor-check-initialized = This map is initialized, so it has things on it that should only spawn during a round. Don't save it.
map-editor-check-no-atmosphere-name = Has atmosphere
map-editor-check-no-atmosphere = This grid has no air at all.
map-editor-check-air-name = Air
map-editor-check-wrong-air = Tile without the right air
map-editor-check-plating-name = Plating under walls
map-editor-check-wall-subfloor-name = No cables or pipes inside walls
map-editor-check-forbidden-name = No forbidden items
map-editor-check-rotation-name = Walls and cables facing south
map-editor-check-alignment-name = Doors in line with walls
map-editor-check-duplicate-name = No duplicates on one tile
map-editor-check-loose-name = Structures anchored
map-editor-check-floating-name = Nothing floating off the grid
map-editor-check-cable-name = APCs, substations and SMESes wired
map-editor-check-cable = {$device}: no {$cable ->
    [HVPower] HV
    [MVPower] MV
   *[other] LV
} cable
map-editor-check-power-name = Machines in range of an LV cable
map-editor-check-links-name = Buttons, conveyors and blast doors linked
map-editor-check-alarms-name = Alarms connected to devices
map-editor-check-cameras-name = Cameras with a router
map-editor-check-camera-no-network = Camera without a network
map-editor-check-camera-no-router = Camera on {$network}, which has no router
map-editor-check-spawns-name = Spawn points
map-editor-check-no-late-join = No late join spawn point
map-editor-check-spawns = {$count ->
    [0] {$job}: no spawn point
    [one] {$job}: {$count} spawn point for {$slots} slots
   *[other] {$job}: {$count} spawn points for {$slots} slots
}
map-editor-check-station-name = Station ID
map-editor-check-no-station = This grid has no BecomesStation component, so it won't be the station.
map-editor-check-station-id = The station ID is {$id}, but the map prototype expects {$expected}.
map-editor-check-docks-name = Docks
map-editor-check-no-dock = {$dock ->
    [DockArrivals] No dock for the arrivals shuttle
    [DockEmergency] No dock for the evac shuttle
   *[other] No dock tagged {$dock}
}
map-editor-check-beacons-name = Beacons inside rooms
map-editor-check-unknown-room-name = Rooms that say what they are
map-editor-check-unknown-room = Room with no beacon or matching doors
map-editor-check-open-room-name = Rooms closed off from space
map-editor-check-open-room = Gap in the walls
map-editor-check-space-door-name = External airlocks on the outside
map-editor-check-access-name = Doors with their usual access
map-editor-check-access-unused = {$door}: the access set on it does nothing, because its electronics decide. Use a door with the right access instead.
map-editor-check-access-changed = {$door}: access was changed, so its look may be wrong
