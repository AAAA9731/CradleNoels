# Run with pwsh after building the mod. Only the loopback address is used by the clients.
param(
    [string]$GameDir = $env:AicGameDir,
    [string]$AssemblyDir,
    [int]$Port = 0
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
if (!$GameDir) { throw 'Pass -GameDir pointing to AliceInCradle_ver030.' }
if (!$AssemblyDir) { $AssemblyDir = Join-Path $project 'bin/Debug/netstandard2.1' }
$dirs = @($AssemblyDir, "$GameDir/AliceInCradle_Data/Managed", "$GameDir/BepInEx/plugins/CradleLoader",
          "$GameDir/BepInEx/core", "$GameDir/BepInEx/plugins/CradleLoader/libs")
$ctx = [Runtime.Loader.AssemblyLoadContext]::Default
$resolver = [Func[Runtime.Loader.AssemblyLoadContext,Reflection.AssemblyName,Reflection.Assembly]]{
    param($context,$name)
    foreach ($dir in $dirs) {
        $file = Join-Path $dir ($name.Name + '.dll')
        if (Test-Path -LiteralPath $file) { return $context.LoadFromAssemblyPath([IO.Path]::GetFullPath($file)) }
    }
    return $null
}
$ctx.add_Resolving($resolver)
$assembly = $ctx.LoadFromAssemblyPath((Resolve-Path "$AssemblyDir/CradleNoels.dll").Path)
$flags = [Reflection.BindingFlags]'Instance,Static,Public,NonPublic'
function TypeOf($name) { $assembly.GetType("CradleNoels.$name", $true) }
function Value($obj,$name) { return ,$obj.GetType().GetProperty($name,$flags).GetValue($obj) }
function Assign($obj,$name,$value) { $obj.GetType().GetProperty($name,$flags).SetValue($obj,$value) }
function NewObject($type,[object[]]$values) {
    ($type.GetConstructors($flags) | Where-Object { $_.GetParameters().Count -eq $values.Count }).Invoke($values)
}
function Assert($ok,$label) { if (!$ok) { throw $label } }

$areaType = TypeOf 'Room.Map.RoomBattlefield'
$areas = $areaType.GetMethod('ReadCatalog',$flags).Invoke($null,@(
    [Xml.Linq.XDocument]::Load("$project/Res/battlefields/catalog.xml"),
    [Xml.Linq.XDocument]::Load("$project/Res/battlefields/encounters.xml")))
$catalogType = TypeOf 'Network.RoomWireCatalog'
$entryType = TypeOf 'Room.Contents.RoomCatalogEntry'
$emptyEntries = [Array]::CreateInstance($entryType,0)
$catalogCtor = $catalogType.GetConstructors($flags) | Where-Object { $_.GetParameters().Count -eq 2 }
# A game renderer is unnecessary. Supply the real battlefield index and exercise the mod-item name fallback.
$mapLookup = [Management.Automation.LanguagePrimitives]::ConvertTo({ return ,$areas }.GetNewClosure(),$catalogCtor.GetParameters()[0].ParameterType)
$entryLookup = [Management.Automation.LanguagePrimitives]::ConvertTo({ param($enemies) return ,$emptyEntries }.GetNewClosure(),$catalogCtor.GetParameters()[1].ParameterType)
$content = $catalogCtor.Invoke(@($mapLookup,$entryLookup))
$sessionType = TypeOf 'Network.RoomSession'
$sessions = [Collections.Generic.List[object]]::new()
$hostSettings = NewObject (TypeOf 'Host.HostRoomSettings') @($Port,'loopback-test',600)
$presetFile = Join-Path ([IO.Path]::GetTempPath()) ("CradleNoels-room-" + [guid]::NewGuid().ToString('N') + ".json")
function HostWithPreset {
    $sessionType.GetMethod('OpenHost',$flags).Invoke($null,@($hostSettings,$content,$presetFile.PSObject.BaseObject,'loopback-test-mods'))
}
$server = HostWithPreset
$sessions.Add($server)
function Join([string]$password) {
    $client = $sessionType.GetMethod('Join',$flags).Invoke($null,@('127.0.0.1',(Value $server 'Port'),$password,$content,'loopback-test-mods'))
    $sessions.Add($client)
    return $client
}
function Until([scriptblock]$condition,$label) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        foreach ($session in $sessions) { $sessionType.GetMethod('Poll',$flags).Invoke($session,@()) }
        if (& $condition) { return }
        Start-Sleep -Milliseconds 10
    } while ($timer.Elapsed.TotalSeconds -lt 8)
    throw "Timed out: $label"
}
function RosterValues($room, $property) {
    ($room.Players | ForEach-Object { "$(Value $_ 'Id')=$(Value $_ $property)" }) -join ','
}
function TeamsHidden($room) {
    @($room.Players | Where-Object { $_.CanChooseFaction -or $_.ShowFaction }).Count -eq 0
}
function IsBalanced($room) {
    $sizes = @(1..$room.Settings.FactionCount | ForEach-Object {
        $faction = $_
        @($room.Players | Where-Object { (Value $_ 'Faction') -eq $faction }).Count
    })
    $stats = $sizes | Measure-Object -Minimum -Maximum -Sum
    $stats.Sum -eq $room.Players.Count -and $stats.Maximum - $stats.Minimum -le 1
}
function RoundZero($settings) {
    $rotation = $settings.GetType().GetMethod('PreviewRotation',$flags).Invoke($settings,(,$areas))
    $rotation.GetType().GetMethod('RoundAt',$flags).Invoke($rotation,@(0))
}
try {
    $first = Join 'loopback-test'
    $second = Join 'loopback-test'
    Until { (Value $first 'InRoom') -and (Value $second 'InRoom') -and (Value $first 'Room').Players.Count -eq 3 } 'initial rosters'
    $hostRoom = Value $server 'Room'
    $one = Value $first 'Room'
    $two = Value $second 'Room'
    Assert ($one.ReadOnly -and !$one.CycleModeCommand.CanExecute($null) -and !$two.CycleSpawnCommand.CanExecute($null)) 'Guest has room editing rights'
    Assert ($one.EditPlayerCommand.CanExecute($null) -and $one.EditRouteCommand.CanExecute($null) -and $one.EditLoadoutCommand.CanExecute($null)) 'Guest cannot inspect details/edit own profile'
    Assert (!$hostRoom.ActionCommand.CanExecute($null) -and $hostRoom.LocalPlayer.Mark -eq '★') 'Start gate or host marker'
    $bad = Join 'wrong'
    Until { (Value $bad 'End') -eq 'Password' } 'wrong password rejection'
    Assert ((RosterValues $hostRoom 'DisplayBackground') -eq (RosterValues $one 'DisplayBackground') -and
        (RosterValues $hostRoom 'DisplayBackground') -eq (RosterValues $two 'DisplayBackground')) 'Random nickname backgrounds differ by viewer'
    $fallback = Value $one.LocalPlayer 'DisplayBackground'
    Assert ($one.LocalPlayer.BackgroundHex -eq '' -and $fallback -ge 0 -and $fallback -le 0xFFFFFF) 'Missing automatic background'
    foreach ($room in @($hostRoom,$one,$one)) {
        $before = Value $room.LocalPlayer 'DisplayBackground'
        $room.RandomizeBackgroundCommand.Execute($null)
        $after = Value $room.LocalPlayer 'DisplayBackground'
        Assert ($after -ne $before -and $room.LocalPlayer.BackgroundHex -ceq ('#{0:X6}' -f $after)) 'Random button must update the preview and RGB field on every click'
        Until { (RosterValues $hostRoom 'DisplayBackground') -eq (RosterValues $one 'DisplayBackground') -and
            (RosterValues $hostRoom 'DisplayBackground') -eq (RosterValues $two 'DisplayBackground') } 'rerolled color synchronized'
    }
    $one.LocalPlayer.BackgroundHex='#000000'
    $two.LocalPlayer.BackgroundHex='#ffffff'
    Until { ($hostRoom.Players | Where-Object BackgroundHex -eq '#000000') -and
        ($one.Players | Where-Object BackgroundHex -eq '#FFFFFF') } 'black and white nickname backgrounds'
    $one.LocalPlayer.BackgroundHex=''
    $hostRoom.LocalPlayer.BackgroundHex='47b8cc'
    Until { (RosterValues $hostRoom 'DisplayBackground') -eq (RosterValues $one 'DisplayBackground') -and
        (RosterValues $hostRoom 'DisplayBackground') -eq (RosterValues $two 'DisplayBackground') -and
        $two.Players[0].BackgroundHex -eq '#47B8CC' } 'clear to original random and custom RGB'
    Assert ((Value $one.LocalPlayer 'DisplayBackground') -eq $fallback) 'Clearing the field rerolled a member'
    $one.LocalPlayer.Nickname='Loop A'
    Assign $one.LocalPlayer 'SkinIndex' 2
    $two.LocalPlayer.Nickname='Loop B'
    $hostRoom.LocalPlayer.Nickname='Room host'
    Until { ($hostRoom.Players | Where-Object Nickname -eq 'Loop A').SkinIndex -eq 2 -and
            ($one.Players | Where-Object Nickname -eq 'Loop B') -and ($two.Players | Where-Object Nickname -eq 'Room host') } 'profile synchronization'

    $settings=$hostRoom.Settings
    Assert ($settings.MainModeLabel -ceq 'PvP' -and !$settings.UsesEnemies -and
        !$one.CycleMainModeCommand.CanExecute($null) -and !$one.CycleAssignmentCommand.CanExecute($null)) 'Guest authority or initial main mode'
    $settings.FactionCount=3
    Until { $two.Settings.FactionCount -eq 3 -and $one.ViewFactions } 'host team count'
    Assert (!$hostRoom.ChooseFactionCommand.CanExecute($hostRoom.Players[1]) -and
        !$one.ChooseFactionCommand.CanExecute($one.Players[0]) -and $one.ChooseFactionCommand.CanExecute($one.LocalPlayer)) 'Self-selection rights'
    $oldSide=Value $one.LocalPlayer 'Faction'
    $hostRoom.ChooseFactionCommand.Execute($hostRoom.LocalPlayer)
    $one.ChooseFactionCommand.Execute($one.LocalPlayer)
    Until { (Value $one.LocalPlayer 'Faction') -eq ($oldSide % 3 + 1) -and
        (Value $two.Players[0] 'Faction') -eq 2 -and (RosterValues $hostRoom 'Faction') -eq (RosterValues $two 'Faction') } 'select own faction'
    $hostRoom.CycleAssignmentCommand.Execute($null)
    Until { (Value $one.Settings 'Assignment') -eq 'Random' -and (Value $two.Settings 'Assignment') -eq 'Random' -and (IsBalanced $two) -and
        (RosterValues $hostRoom 'Faction') -eq (RosterValues $two 'Faction') } 'balanced random teams across three factions'
    Assert ((TeamsHidden $hostRoom) -and (TeamsHidden $one) -and (TeamsHidden $two)) 'A random team is visible in the lobby'
    $settings.FactionCount=2
    Until { $two.Settings.FactionCount -eq 2 -and (IsBalanced $two) } 'balanced uneven participant count'
    foreach ($rotationMode in 'Default','Random') {
        Assign $settings 'Mode' ([Enum]::Parse((TypeOf 'Room.Map.RotationMode'),$rotationMode))
        $round=RoundZero $settings
        Assert ((Value $round 'Map') -and $null -ne (Value $round 'Enemies') -and (Value $round 'Enemies').Count -eq 0) "PvP spawned map enemies in $rotationMode"
    }
    $hostRoom.CycleMainModeCommand.Execute($null)
    Until { $two.Settings.MainModeLabel -ceq 'PvE' -and !(Value $two.LocalPlayer 'Faction') -and !$one.ViewFactions } 'all allies in PvE'
    $opponents=$settings.GetType().GetMethod('AreOpponents',$flags)
    Assert (!$opponents.Invoke($settings,@(1,2)) -and !$settings.UsesFactions -and $settings.UsesEnemies -and
        (Value (RoundZero $settings) 'Enemies').Count -gt 0 -and !$one.LocalPlayer.CanChooseFaction) 'PvE combat rules'
    Assign $settings 'Mode' ([Enum]::Parse((TypeOf 'Room.Map.RotationMode'),'Default'))
    Assert ($null -eq (Value (RoundZero $settings) 'Enemies')) 'PvE default should use the map summoner'
    $hostRoom.CycleMainModeCommand.Execute($null)
    Until { $two.Settings.MainModeLabel -ceq 'PvPvE' -and $one.ViewSpawns -and $one.ViewFactions -and (IsBalanced $one) } 'PvPvE random factions and enemies'
    Assert ($opponents.Invoke($settings,@(1,2)) -and !$opponents.Invoke($settings,@(1,1))) 'PvPvE opposing factions'
    $settings.FactionCount=3
    $hostRoom.CycleAssignmentCommand.Execute($null)
    $hostRoom.CycleAssignmentCommand.Execute($null)
    Until { $one.LocalPlayer.CanChooseFaction -and $two.Settings.FactionCount -eq 3 } 'PvPvE self-selection'
    foreach ($room in @($hostRoom,$one,$two)) {
        foreach ($member in $room.Players) {
            Assert ($member.CanChooseFaction -eq $member.IsLocal -and $member.ShowFaction -eq !$member.IsLocal) 'Manual team controls were not restored'
        }
    }
    Assign $settings 'Mode' ([Enum]::Parse((TypeOf 'Room.Map.RotationMode'),'Custom'))
    $settings.UnlockDangerCap=$true
    $settings.InitialDanger=180
    $item=NewObject $entryType @('addon.test.item','Sample item',[Enum]::Parse((TypeOf 'Room.RoomEntryKind'),'Item'))
    $gear=NewObject (TypeOf 'Room.RoomConfigEntry') @($item)
    $gear.Quantity=3
    $settings.Loadout.Add($gear)
    $slot=NewObject (TypeOf 'Room.Map.RoomRoundSlot') @($areas[1])
    $encounter=Value $slot 'Encounter'
    Assign $encounter 'UseNative' $false
    $monster=NewObject $entryType @('addon.test.enemy','Sample enemy',[Enum]::Parse((TypeOf 'Room.RoomEntryKind'),'Enemy'))
    $spawn=NewObject (TypeOf 'Room.RoomConfigEntry') @($monster)
    $spawn.Quantity=7
    (Value $encounter 'Enemies').Add($spawn)
    (Value $settings 'Sequence').Add($slot)
    Until { $two.Settings.RoundCount -eq 1 -and $one.Settings.Loadout.Count -eq 1 } 'custom rules'
    $received=(Value $two.Settings 'Sequence')[0]
    Assert ((Value $received 'Battlefield').Label -eq $areas[1].Label -and (Value (Value $received 'Encounter') 'Enemies')[0].Quantity -eq 7) 'Wrong map or enemy quantity'
    Assert ($one.Settings.Loadout[0].Name -eq 'Sample item' -and $two.Settings.InitialDanger -eq 180 -and (Value $two.Settings 'NextMatchSeed') -eq (Value $settings 'NextMatchSeed')) 'Inconsistent loadout, danger or seed'
    $viewer=NewObject (TypeOf 'Room.Map.RoomRouteViewModel') @($two.Settings,$areas,$emptyEntries,$false)
    Assert ($viewer.ViewCustom -and !$viewer.AddCommand.CanExecute($null) -and !$viewer.MapCommand.CanExecute($null) -and
        !$viewer.RemoveCommand.CanExecute($null) -and !$viewer.ToggleEnemiesCommand.CanExecute($null)) 'Read-only sequence offered editing'
    $viewer.Randomness=1
    Assert ($two.Settings.Randomness -eq $settings.Randomness -and $viewer.EnemiesCommand.CanExecute($null)) 'Guest cannot inspect enemies or can change randomness'
    $hostRoom.CycleMainModeCommand.Execute($null)
    Until { $two.Settings.MainModeLabel -ceq 'PvP' } 'pure PvP custom route'
    Assert ((Value (RoundZero $two.Settings) 'Enemies').Count -eq 0 -and !$viewer.EnemiesCommand.CanExecute($null)) 'Custom PvP should suppress configured enemies'
    $hostRoom.CycleMainModeCommand.Execute($null)
    $hostRoom.CycleMainModeCommand.Execute($null)
    Until { $two.Settings.MainModeLabel -ceq 'PvPvE' -and (Value (RoundZero $two.Settings) 'Enemies')['addon.test.enemy'] -eq 7 } 'restoring configured PvPvE monsters'
    $hostRoom.CycleAssignmentCommand.Execute($null)
    Until { !$one.LocalPlayer.CanChooseFaction -and (IsBalanced $one) } 'random allocation before membership changes'
    $gear.Quantity=9
    Until { $two.Settings.Loadout[0].Quantity -eq 9 } 'live quantity edit'

    $one.ActionCommand.Execute($null)
    Until { ($two.Players | Where-Object Nickname -eq 'Loop A').Mark -eq '√' -and $one.LocalPlayer.Ready } 'ready on every roster'
    Assert (!$hostRoom.ActionCommand.CanExecute($null)) 'Second guest was not ready'
    $one.ActionCommand.Execute($null)
    Until { !$one.LocalPlayer.Ready -and !($two.Players | Where-Object Nickname -eq 'Loop A').Ready } 'cancel ready'
    $target=$hostRoom.Players | Where-Object Nickname -eq 'Loop B'
    Assert (!$one.KickCommand.CanExecute($one.Players[0]) -and !$hostRoom.KickCommand.CanExecute($hostRoom.LocalPlayer) -and $hostRoom.KickCommand.CanExecute($target)) 'Kick permissions'
    $hostRoom.KickCommand.Execute($target)
    Until { (Value $second 'End') -eq 'Kicked' -and $one.Players.Count -eq 2 } 'only the selected peer was removed'
    Assert (!(Value $first 'End').value__ -and !$hostRoom.KickCommand.CanExecute($target)) 'Stale kick or collateral disconnect'
    $again=Join 'loopback-test'
    Until { (Value $again 'InRoom') -and (Value $again 'Room').Settings.Loadout.Count -eq 1 } 'late join gets current settings'
    $rejoined=Value $again 'Room'
    Assert ((IsBalanced $rejoined) -and (RosterValues $rejoined 'Faction') -eq (RosterValues $hostRoom 'Faction') -and
        (RosterValues $rejoined 'DisplayBackground') -eq (RosterValues $hostRoom 'DisplayBackground') -and
        $rejoined.Settings.MainModeLabel -ceq 'PvPvE') 'Late join lost teams, mode or nickname backgrounds'
    Assert (TeamsHidden $rejoined) 'Late join displayed random teams'
    (Value $again 'Room').ActionCommand.Execute($null)
    $one.ActionCommand.Execute($null)
    Until { $hostRoom.ActionCommand.CanExecute($null) } 'all guests ready'
    Assert (!(Test-Path -LiteralPath $presetFile)) 'Lobby edits overwrote the preset before start'
    # The final edit happens between network polls. The start JSON must carry it.
    $hostRoom.Settings.InitialDanger=197
    $hostRoom.ActionCommand.Execute($null)
    Until { $one.Started -and (Value $again 'Room').Started } 'synchronized start'
    Assert ($hostRoom.Started -and !$hostRoom.ActionCommand.CanExecute($null) -and !$hostRoom.CanManage) 'Start state not locked'
    Assert ((TeamsHidden $hostRoom) -and (TeamsHidden $one) -and (TeamsHidden $rejoined)) 'Starting the game revealed random teams in the lobby'
    $json=[IO.File]::ReadAllText($presetFile)
    $saved=$json | ConvertFrom-Json
    Assert ($saved.version -eq 1 -and $saved.mainMode -ceq 'PvPvE' -and $saved.roundOrder -ceq 'Custom' -and
        $saved.assignment -ceq 'Random' -and $saved.factionCount -eq 3 -and $saved.initialDanger -eq 197 -and
        $saved.sequence[0].enemies[0].quantity -eq 7 -and $saved.sequence[0].battlefield -eq (Value $areas[1] 'ImagePath') -and
        $saved.loadout[0].quantity -eq 9 -and !$json.Contains('loopback-test')) 'Wrong JSON on disk'
    $encode=(TypeOf 'Network.MatchConfiguration').GetMethod('Encode',$flags)
    foreach ($guest in @($one,$rejoined)) {
        Assert ([Text.Encoding]::UTF8.GetString($encode.Invoke($null,@($guest.Settings,$true))) -ceq $json) 'Guest started with a different JSON configuration'
    }
    $late=Join 'loopback-test'
    Until { (Value $late 'End') -eq 'Started' } 'started room rejected a new join'
    $server.Dispose()
    Until { (Value $first 'End') -eq 'Closed' } 'host closed'
    $reopened=HostWithPreset
    $sessions.Add($reopened)
    $restored=Value $reopened 'Room'
    Assert ($restored.Players.Count -eq 1 -and !$restored.Started -and
        $restored.Settings.MainModeLabel -ceq 'PvPvE' -and $restored.Settings.InitialDanger -eq 197 -and
        $restored.Settings.FactionCount -eq 3 -and $restored.Settings.Loadout[0].Quantity -eq 9 -and
        (Value (RoundZero $restored.Settings) 'Enemies')['addon.test.enemy'] -eq 7) 'New host room lost saved rules'
    $restored.Settings.Rounds=12
    $server=$reopened
    $retry=Join 'loopback-test'
    Until { (Value $retry 'InRoom') } 'guest joins restored room'
    (Value $retry 'Room').ActionCommand.Execute($null)
    Until { $restored.ActionCommand.CanExecute($null) } 'restored room ready'
    $restored.ActionCommand.Execute($null)
    Assert ($restored.Started -and ([IO.File]::ReadAllText($presetFile) | ConvertFrom-Json).rounds -eq 12) 'Second start did not replace the JSON'
    "PASS 127.0.0.1 port $(Value $server 'Port'): two guests, password, nickname background rerolls, game modes, faction choice and hidden random assignments, room settings, ready/cancel, selected kick, rejoin, start JSON on both peers, saved preset restore and replacement."
}
finally {
    foreach ($s in $sessions) { $s.Dispose() }
    [IO.File]::Delete($presetFile)
    $ctx.remove_Resolving($resolver)
}
