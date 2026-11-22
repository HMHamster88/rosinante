param(
    [string]$MusicDir = "",
    [string]$OutFile = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
if ([string]::IsNullOrEmpty($MusicDir)) { $MusicDir = Join-Path $root "..\assets\music" }
if ([string]::IsNullOrEmpty($OutFile)) { $OutFile = Join-Path $MusicDir "tracks.txt" }

$extensions = @(".mod", ".s3m", ".xm", ".it", ".stm", ".669", ".umx")
$files = Get-ChildItem -Path $MusicDir -File |
    Where-Object { $extensions -contains $_.Extension.ToLowerInvariant() } |
    Sort-Object Name

$lines = foreach ($file in $files) { "res://assets/music/$($file.Name)" }

$encoding = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($OutFile, (($lines -join "`n") + "`n"), $encoding)

Write-Host ("wrote {0}: {1} tracks" -f $OutFile, $files.Count)
