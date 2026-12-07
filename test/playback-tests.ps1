# Drives BlackBox.Playback / MapTransform with a made-up raid; no game needed.
# Usage: pwsh -File build.ps1; pwsh -File test\playback-tests.ps1
$ErrorActionPreference = 'Stop'
$asm = [Reflection.Assembly]::LoadFrom("$PSScriptRoot\..\out\BlackBox.dll")
if (-not $asm.GetType('BlackBox.Playback')) { throw 'BlackBox.Playback not found in out\BlackBox.dll' }

$script:failed = 0
function Check($name, $cond) { if ($cond) { "  ok   $name" } else { "  FAIL $name"; $script:failed++ } }
function Near($a, $b) { [math]::Abs($a - $b) -lt 0.001 }
function P($id, $x = 0, $z = 0, $role = 'assault', $side = 'Savage') {
    $s = [BlackBox.Someone]::new()
    $s.id = $id; $s.name = "N-$id"; $s.side = $side; $s.role = $role; $s.level = 1; $s.ai = $id -ne 'me'
    $s.x = $x; $s.z = $z
    $s
}
function Others([object[]]$people) {
    $list = [System.Collections.Generic.List[BlackBox.Someone]]::new()
    foreach ($p in $people) { $list.Add($p) }
    , $list
}

"MapTransform: game (x, z) -> map fractions, y down"
$m = [BlackBox.MapTransform]::FromBounds(0, 0, 0, 100, 100, 200, 100)
Check 'aspect from viewBox' (Near $m.Aspect 2)
$a = $m.ToMap(0, 0); $b = $m.ToMap(100, 100); $c = $m.ToMap(50, 25)
Check 'min corner bottom-left' ((Near $a.x 0) -and (Near $a.y 1))
Check 'max corner top-right' ((Near $b.x 1) -and (Near $b.y 0))
Check 'middle point' ((Near $c.x 0.5) -and (Near $c.y 0.75))
$r90 = [BlackBox.MapTransform]::FromBounds(90, 0, 0, 100, 100, 100, 100)
$a = $r90.ToMap(100, 0); $b = $r90.ToMap(0, 100)
Check 'rotated 90: (100,0) top-right' ((Near $a.x 1) -and (Near $a.y 0))
Check 'rotated 90: (0,100) bottom-left' ((Near $b.x 0) -and (Near $b.y 1))

"Build a raid"
$rec = [BlackBox.Recorder]::new()
$rec.Start('nomap', 'x', 0, (P 'me'))
$rec.Tick(0, (P 'me' 0 0), { Others @((P 'bot1' 10 10)) })
$rec.Tick(1, (P 'me' 10 0), { Others @() })
$rec.Tick(2, (P 'me' 20 0), { Others @((P 'bot1' 20 20)) })
$rec.Hit(3, (P 'me' 20 0), (P 'bot1' 20 20), [float[]]@(20, 0, 20), 'Chest', 40, 'Bullet', 'tplA')
$rec.Died(4, (P 'bot1' 20 20), (P 'me' 20 0), 'Head', 'Bullet', 'tplB')
$rec.Died(5, (P 'bot3' 30 30), (P 'bot2' 40 40 'pmcUSEC' 'Usec'), 'Chest', 'Bullet', $null)
$rec.Died(6, (P 'me' 20 0), (P 'bot2' 34 0 'pmcUSEC' 'Usec'), 'Head', 'Bullet', 'tplA')
$raid = $rec.Finish(8)
$raid.names['tplA'] = 'AK-74N'

"Fallback map (no Dynamic Maps art) fits everything recorded"
$fit = [BlackBox.MapTransform]::Fit($raid)
Check 'square' (Near $fit.Aspect 1)
$all = @($raid.path | ForEach-Object { $fit.ToMap($_[1], $_[3]) })
Check 'path inside 0..1' (-not ($all | Where-Object { $_.x -lt 0 -or $_.x -gt 1 -or $_.y -lt 0 -or $_.y -gt 1 }))

$pb = [BlackBox.Playback]::new($raid, [BlackBox.MapTransform]::FromBounds(0, 0, 0, 100, 100, 100, 100))

"Positions are interpolated between samples"
$f = $pb.At(1.5, $false)
Check 'you at x=15' ($f.HasMe -and (Near $f.Me.x 0.15) -and (Near $f.Me.y 1))
Check 'walked path has 2 points' ($f.Walked -eq 2)
Check 'bot1 3/4 of the way from (10,10) to (20,20)' ($f.Bots.Count -eq 1 -and (Near $f.Bots[0].at.x 0.175) -and (Near $f.Bots[0].at.y 0.825) -and $f.Bots[0].kind -eq 'scav')

"Shots fade over 4 s"
Check 'shot fully visible at hit' ($pb.At(3, $false).Shots.Count -eq 1 -and (Near $pb.At(3, $false).Shots[0].alpha 1))
Check 'half faded 2 s later' (Near $pb.At(5, $false).Shots[0].alpha 0.5)
Check 'gone after 4 s' ($pb.At(7.5, $false).Shots.Count -eq 0)

"Deaths"
$f = $pb.At(4.5, $false)
Check 'dead bot1 no longer drawn' ($f.Bots.Count -eq 0)
Check 'your kill marked' ($f.Deaths.Count -eq 1 -and $f.Deaths[0].kind -eq 'kill' -and $f.Deaths[0].hasFrom)
Check 'others kills hidden by default' ($pb.At(5.5, $false).Deaths.Count -eq 1)
Check 'others kills shown when asked' ($pb.At(5.5, $true).Deaths.Count -eq 2)
Check 'you vanish after your death' (-not $pb.At(6.5, $false).HasMe -and $pb.At(5.9, $false).HasMe)

"Who's who colours"
Check 'pmc' ([BlackBox.Playback]::Kind($raid.people[3]) -eq 'pmc')
Check 'you are player' ([BlackBox.Playback]::Kind($raid.people[0]) -eq 'player')

"Events and verdict"
Check 'events sorted by time' (($pb.Events | ForEach-Object t) -join ',' -eq '3,4,5,6')
Check 'kill text' ($pb.Events[1].text -eq 'You killed N-bot1 (assault) (unknown weapon, Head)')
Check 'hit text' ($pb.Events[0].kind -eq 'hit' -and $pb.Events[0].text -like 'Hit by N-bot1 (assault): 40 to Chest*')
Check 'verdict names killer and weapon' ($pb.Verdict -like 'Killed at 0:06 by N-bot2 (pmcUSEC) with AK-74N (Head, 14 m)*')

if ($script:failed) { throw "$script:failed check(s) failed" }
'All checks passed'
