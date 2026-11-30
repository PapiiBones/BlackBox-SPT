# Builds a replay from fake raid data, the same way Writer.cs does in game, so the viewer can be checked without playing.
param([string]$Spt = 'F:\SPT-Installer', [string]$Map = 'TarkovStreets', [string]$Out = "$PSScriptRoot\sample-replay.html")
$dm = "$Spt\BepInEx\plugins\mpstark-dynamicmaps"
$cfgFile = Get-ChildItem "$dm\Maps" -Filter *.jsonc -Recurse | Where-Object { (Get-Content $_.FullName -Raw) -match "`"$Map`"" } | Select-Object -First 1
# Strip // comments (not inside strings) so ConvertFrom-Json accepts it.
$raw = (Get-Content $cfgFile.FullName) | ForEach-Object { $_ -replace '^((?:[^"/]|"[^"]*")*)//.*$', '$1' }
$cfg = ($raw -join "`n") | ConvertFrom-Json
$layer = $cfg.Layers.PSObject.Properties.Value | Where-Object { $_.Level -eq $cfg.DefaultLevel } | Select-Object -First 1
$svg = Get-Content (Join-Path $dm $layer.ImagePath) -Raw
$svg = $svg.Substring($svg.IndexOf('<svg'))
$mapCfg = @{ name = $cfg.DisplayName; rotation = $cfg.CoordinateRotation; bounds = $layer.ImageBounds } | ConvertTo-Json -Compress -Depth 5

# Fake raid: walk Pinewood Hotel (-35, 64) -> Cardinal Apartments (99, -71), kill two scavs, die to a PMC.
$path = @(); $n = 300
for ($i = 0; $i -le $n; $i++) { $f = $i / $n; $path += ,@($i, [math]::Round(-35 + 134 * $f, 1), 2.0, [math]::Round(64 - 135 * $f, 1), 135) }
$bots = @()
for ($t = 0; $t -le $n; $t += 2) {
  $bots += @{ t = $t; p = @(
    ,@(1, [math]::Round(20 + 10 * [math]::Sin($t / 20), 1), 2, 10)
    ,@(2, 60, 2, [math]::Round(-20 - $t / 10, 1))
    ,@(3, [math]::Round(130 - $t / 5, 1), 2, -90)
    ,@(4, -120, 2, 200)) }
}
$raid = @{
  map = $Map; started = '2026-11-30 18:00'; duration = $n; me = 0
  people = @(
    @{ name = 'You'; side = 'Usec'; role = ''; level = 42; ai = $false },
    @{ name = 'Vasya'; side = 'Savage'; role = 'assault'; level = 1; ai = $true },
    @{ name = 'Petya'; side = 'Savage'; role = 'marksman'; level = 1; ai = $true },
    @{ name = 'Wolfgang'; side = 'Bear'; role = 'pmcBEAR'; level = 37; ai = $true },
    @{ name = 'Kaban'; side = 'Savage'; role = 'bossBoar'; level = 1; ai = $true })
  path = $path; bots = $bots
  deaths = @(
    @{ t = 95; victim = 1; killer = 0; part = 'Head'; cause = 'Bullet'; weapon = '5447a9cd4bdc2dbd208b4567'; at = @(25, 2, 10); from = @(-7, 2, 22) },
    @{ t = 180; victim = 2; killer = 0; part = 'Chest'; cause = 'Bullet'; weapon = '5447a9cd4bdc2dbd208b4567'; at = @(60, 2, -38); from = @(45, 2, -18) },
    @{ t = 280; victim = 0; killer = 3; part = 'Head'; cause = 'Bullet'; weapon = '5bb2475ed4351e00853264e3'; at = @(90, 2, -62); from = @(74, 2, -90) })
  hits = @(
    @{ t = 271; by = 3; dmg = 35; part = 'Chest'; cause = 'Bullet'; weapon = '5bb2475ed4351e00853264e3'; at = @(86, 2, -57); from = @(76, 2, -90) },
    @{ t = 276; by = 3; dmg = 22; part = 'LeftArm'; cause = 'Bullet'; weapon = '5bb2475ed4351e00853264e3'; at = @(88, 2, -60); from = @(75, 2, -90) },
    @{ t = 280; by = 3; dmg = 40; part = 'Head'; cause = 'Bullet'; weapon = '5bb2475ed4351e00853264e3'; at = @(90, 2, -62); from = @(74, 2, -90) })
  names = @{ '5447a9cd4bdc2dbd208b4567' = 'M4A1'; '5bb2475ed4351e00853264e3' = 'HK 416A5' }
}
$data = $raid | ConvertTo-Json -Compress -Depth 8
$tpl = Get-Content "$PSScriptRoot\..\viewer\viewer.html" -Raw
$html = $tpl.Replace('/*BB_DATA*/null', $data.Replace('</', '<\/')).Replace('/*BB_MAP*/null', $mapCfg.Replace('</', '<\/')).Replace('<!--BB_SVG-->', $svg)
Set-Content $Out $html -Encoding utf8
"wrote $Out ($([int]((Get-Item $Out).Length / 1KB)) KB) using $($cfgFile.Name), layer $($layer.ImagePath)"
