param(
    [string]$MapFolder = (Split-Path -Parent $PSScriptRoot)
)

Add-Type -AssemblyName System.Drawing

$pathingPath = Join-Path $MapFolder "terrain_pathing.png"
if (-not (Test-Path $pathingPath)) {
    Write-Output "FAIL: $pathingPath not found"
    exit 1
}

$bitmap = [System.Drawing.Bitmap]::FromFile($pathingPath)
$worldMin = -160.0
$quadSize = 2.0
$failures = 0

function Test-Ground([double]$x, [double]$z) {
    $px = [int][Math]::Floor(($x - $worldMin) / $quadSize)
    $pz = [int][Math]::Floor(($z - $worldMin) / $quadSize)
    if ($px -lt 0 -or $pz -lt 0 -or $px -ge $bitmap.Width -or $pz -ge $bitmap.Height) { return $false }
    $code = $bitmap.GetPixel($px, $pz).R
    return (($code -band 8) -ne 0)
}

function Test-Ring([string]$label, [double]$centerX, [double]$centerZ, [double]$radius, [int]$count) {
    $ok = 0
    for ($i = 0; $i -lt $count; $i++) {
        $angle = [Math]::PI * 2.0 * $i / $count
        $x = $centerX + [Math]::Cos($angle) * $radius
        $z = $centerZ + [Math]::Sin($angle) * $radius
        if (Test-Ground $x $z) { $ok++ }
    }
    $pass = ($ok -eq $count)
    if (-not $pass) { $script:failures++ }
    Write-Output ("{0} {1}: {2}/{3}" -f $(if ($pass) { "PASS" } else { "FAIL" }), $label, $ok, $count)
}

function Test-Center([string]$label, [double]$x, [double]$z) {
    $pass = Test-Ground $x $z
    if (-not $pass) { $script:failures++ }
    Write-Output ("{0} {1}: ({2},{3})" -f $(if ($pass) { "PASS" } else { "FAIL" }), $label, $x, $z)
}

Write-Output ("pathing image: {0}x{1}, Ground bit = 8" -f $bitmap.Width, $bitmap.Height)

$codes = @{}
for ($y = 0; $y -lt $bitmap.Height; $y++) {
    for ($x = 0; $x -lt $bitmap.Width; $x++) {
        $r = $bitmap.GetPixel($x, $y).R
        if ($codes.ContainsKey($r)) { $codes[$r]++ } else { $codes[$r] = 1 }
    }
}
$codeText = ($codes.GetEnumerator() | Sort-Object Name | ForEach-Object { "{0}={1}" -f $_.Name, $_.Value }) -join ", "
Write-Output ("pathing codes: {0}" -f $codeText)
$onlyWaterLand = $true
foreach ($key in $codes.Keys) {
    if ($key -ne 5 -and $key -ne 44) { $onlyWaterLand = $false }
}
if (-not $onlyWaterLand) { $failures++ }
Write-Output ("{0} pathing codes only 5 and 44" -f $(if ($onlyWaterLand) { "PASS" } else { "FAIL" }))

Test-Center "arena 1 center" 0 84
Test-Ring "arena 1 spawn ring" 0 84 30 12
Test-Ring "arena 1 vent ring" 0 84 18 4

Test-Center "arena 2 center" -79 -67
Test-Ring "arena 2 spawn ring" -79 -67 21.5 12
Test-Ring "arena 2 vent ring" -79 -67 18 4

Test-Center "arena 3 center" 81 -67
Test-Ring "arena 3 spawn ring" 81 -67 25.5 12
Test-Ring "arena 3 vent ring" 81 -67 18 4

Test-Center "shop center" 0 4
Test-Ring "shop spawn ring" 0 4 8 12
Test-Ring "shop booth ring" 0 4 5 5

$islandOk = 0
$islandTotal = 0
for ($gz = -11; $gz -le 11; $gz += 1) {
    for ($gx = -11; $gx -le 11; $gx += 1) {
        $x = 0 + $gx
        $z = 4 + $gz
        if (([Math]::Pow($x - 0, 2) + [Math]::Pow($z - 4, 2)) -le (11 * 11)) {
            $islandTotal++
            if (Test-Ground $x $z) { $islandOk++ }
        }
    }
}
$islandPass = ($islandOk -eq $islandTotal)
if (-not $islandPass) { $failures++ }
Write-Output ("{0} shop island radius 11 m: {1}/{2}" -f $(if ($islandPass) { "PASS" } else { "FAIL" }), $islandOk, $islandTotal)

$bitmap.Dispose()
Write-Output ("result={0} failures={1}" -f $(if ($failures -eq 0) { "PASS" } else { "FAIL" }), $failures)
exit $(if ($failures -eq 0) { 0 } else { 1 })
