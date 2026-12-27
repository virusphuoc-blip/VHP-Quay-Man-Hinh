# Use a quiet Windows desktop. The smoke test plays a short tone and captures system audio.
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Split-Path $PSScriptRoot -Parent)
$run = Join-Path $PWD 'build\test'
& ./publish.ps1 -SmokeTest
Set-Location -LiteralPath $run
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $run 'tone.wav')))
try {
    $writer.Write([Text.Encoding]::ASCII.GetBytes('RIFF'))
    $writer.Write([int]44136)
    $writer.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt '))
    $writer.Write([int]16)
    $writer.Write([int16]1)
    $writer.Write([int16]1)
    $writer.Write([int]44100)
    $writer.Write([int]88200)
    $writer.Write([int16]2)
    $writer.Write([int16]16)
    $writer.Write([Text.Encoding]::ASCII.GetBytes('data'))
    $writer.Write([int]44100)
    for ($i = 0; $i -lt 22050; $i++) {
        $p = [math]::PI * $i / 22050
        $writer.Write([int16](1800 * [math]::Sin(650 * $p) * [math]::Pow([math]::Sin($p),2)))
    }
} finally { $writer.Dispose() }
& '.\VHP - Quay Màn Hình.exe' | Out-Host
$code = $LASTEXITCODE
Get-Content -LiteralPath 'test.log' -Tail 36
if ($code -ne 0 -or (Get-Content test.log -Tail 1) -notmatch 'PASS') { throw 'Smoke test failed' }
