[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$OutDir,
    [int]$DurationMilliseconds = 6000,
    [int]$IntervalMilliseconds = 50,
    [int]$X,
    [int]$Y,
    [int]$Width,
    [int]$Height
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
if (-not $PSBoundParameters.ContainsKey('X')) { $X = $screen.X }
if (-not $PSBoundParameters.ContainsKey('Y')) { $Y = $screen.Y }
if (-not $PSBoundParameters.ContainsKey('Width')) { $Width = $screen.Width }
if (-not $PSBoundParameters.ContainsKey('Height')) { $Height = $screen.Height }

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
Get-ChildItem -LiteralPath $OutDir -File -ErrorAction SilentlyContinue | Remove-Item -Force

$rows = New-Object System.Collections.Generic.List[string]
$rows.Add('frame,elapsedMs,utc,file,meanLuma,brightFraction')
$captureRegion = New-Object System.Drawing.Rectangle($X, $Y, $Width, $Height)
$stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
$index = 0

while ($stopwatch.ElapsedMilliseconds -lt $DurationMilliseconds) {
    $frameStart = $stopwatch.ElapsedMilliseconds
    $bitmap = New-Object System.Drawing.Bitmap($Width, $Height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen($X, $Y, 0, 0, $captureRegion.Size)
    }
    finally {
        $graphics.Dispose()
    }

    $sum = 0.0
    $bright = 0
    $samples = 0
    for ($py = 0; $py -lt $Height; $py += 20) {
        for ($px = 0; $px -lt $Width; $px += 20) {
            $color = $bitmap.GetPixel($px, $py)
            $sum += ($color.R + $color.G + $color.B) / 3.0
            if ($color.R -gt 200 -and $color.G -gt 200 -and $color.B -gt 200) {
                $bright++
            }
            $samples++
        }
    }

    $framePath = Join-Path $OutDir ('frame-{0:D4}.jpg' -f $index)
    $bitmap.Save($framePath, [System.Drawing.Imaging.ImageFormat]::Jpeg)
    $bitmap.Dispose()
    $mean = if ($samples -gt 0) { $sum / $samples } else { 0 }
    $brightFraction = if ($samples -gt 0) { $bright / [double]$samples } else { 0 }
    $rows.Add(('{0},{1},{2},{3},{4:F2},{5:F4}' -f `
        $index, $frameStart, (Get-Date).ToUniversalTime().ToString('o'), $framePath, $mean, $brightFraction))
    $index++

    $sleep = $IntervalMilliseconds - [int]($stopwatch.ElapsedMilliseconds - $frameStart)
    if ($sleep -gt 0) {
        Start-Sleep -Milliseconds $sleep
    }
}

$stopwatch.Stop()
[System.IO.File]::WriteAllLines((Join-Path $OutDir 'frames.csv'), $rows, [System.Text.Encoding]::UTF8)
Write-Output ('frames={0} elapsedMs={1} region={2},{3} {4}x{5}' -f $index, $stopwatch.ElapsedMilliseconds, $X, $Y, $Width, $Height)
