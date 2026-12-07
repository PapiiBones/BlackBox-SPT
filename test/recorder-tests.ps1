# Drives BlackBox.Recorder with made-up players and times; no game needed.
# Usage: pwsh -File build.ps1; pwsh -File test\recorder-tests.ps1
$ErrorActionPreference = 'Stop'
$asm = [Reflection.Assembly]::LoadFrom("$PSScriptRoot\..\out\BlackBox.dll")
if (-not $asm.GetType('BlackBox.Recorder')) { throw 'BlackBox.Recorder not found in out\BlackBox.dll' }

$script:failed = 0
function Check($name, $cond) {
    if ($cond) { "  ok   $name" } else { "  FAIL $name"; $script:failed++ }
}
function P($id, $x = 0, $y = 0, $z = 0) {
    $s = [BlackBox.Someone]::new()
    $s.id = $id; $s.name = "N-$id"; $s.side = 'Savage'; $s.role = 'assault'; $s.level = 1; $s.ai = $id -ne 'me'
    $s.x = $x; $s.y = $y; $s.z = $z
    $s
}
function Others([object[]]$people) {
    $list = [System.Collections.Generic.List[BlackBox.Someone]]::new()
    foreach ($p in $people) { $list.Add($p) }
    , $list
}

"Start registers you first (0.1.0 bug: raid used before it existed)"
$r = [BlackBox.Recorder]::new()
$r.Start('bigmap', '2026-12-02 10:00', 100, (P 'me'))
$raid = $r.Finish(100)
Check 'me is person 0' ($raid.me -eq 0)
Check 'people has you' ($raid.people.Count -eq 1 -and $raid.people[0].name -eq 'N-me' -and -not $raid.people[0].ai)
Check 'map and start kept' ($raid.map -eq 'bigmap' -and $raid.started -eq '2026-12-02 10:00')

"Sampling: you every 1 s, everyone else every 2 s, others read only when due"
$r = [BlackBox.Recorder]::new()
$r.Start('bigmap', 'x', 100, (P 'me'))
$script:calls = 0
$bots = { $script:calls++; Others @((P 'me' 1 1 1), (P 'bot1' 5 0 5)) }
foreach ($t in 100, 100.5, 101, 101.5, 102) { $r.Tick($t, (P 'me' ($t - 100) 0 0), $bots) }
$raid = $r.Finish(102.3)
Check 'path sampled at t=0,1,2' ($raid.path.Count -eq 3 -and $raid.path[1][0] -eq 1 -and $raid.path[1][1] -eq 1)
Check 'bots sampled at t=0,2' ($raid.bots.Count -eq 2 -and $raid.bots[1].t -eq 2)
Check 'others list read only twice' ($script:calls -eq 2)
Check 'you are not in bot frames' ($raid.bots[0].p.Count -eq 1 -and $raid.bots[0].p[0][0] -eq 1)
Check 'duration rounded to 0.1 s' ($raid.duration -eq [float]2.3)

"Dead players have no path samples"
$r = [BlackBox.Recorder]::new()
$r.Start('bigmap', 'x', 0, (P 'me'))
$r.Tick(0, $null, { Others @() })
Check 'null me skips the path' ($r.Finish(1).path.Count -eq 0)

"Deaths and hits refer to people by index"
$r = [BlackBox.Recorder]::new()
$r.Start('bigmap', 'x', 10, (P 'me'))
$r.Tick(10, (P 'me'), { Others @((P 'bot1')) })
$r.Hit(12, (P 'me' 1 2 3), (P 'bot1'), [float[]]@(9, 9, 9), 'Chest', 40.04, 'Bullet', 'tplA')
$r.Died(13, (P 'bot2' 4 5 6), (P 'me' 7 8 9), 'Head', 'Bullet', 'tplB')
$r.Died(14, (P 'me' 1 1 1), $null, 'Chest', 'Fall', $null)
$raid = $r.Finish(15)
Check 'bot1 keeps index 1 across frame and hit' ($raid.hits[0].by -eq 1)
Check 'hit at your position, from shooter' ($raid.hits[0].at[2] -eq 3 -and $raid.hits[0].from[0] -eq 9 -and $raid.hits[0].dmg -eq 40)
Check 'new victim gets next index' ($raid.deaths[0].victim -eq 2 -and $raid.deaths[0].killer -eq 0)
Check 'death times are raid-relative' ($raid.deaths[0].t -eq 3)
Check 'death positions' ($raid.deaths[0].at[0] -eq 4 -and $raid.deaths[0].from[0] -eq 7)
Check 'no killer is -1 with no from' ($raid.deaths[1].killer -eq -1 -and $null -eq $raid.deaths[1].from)

if ($script:failed) { throw "$script:failed check(s) failed" }
'All checks passed'
