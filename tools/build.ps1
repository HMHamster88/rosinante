param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",

    [string]$GodotPath = "",

    [switch]$SkipTracker,
    [switch]$SkipImport,
    [switch]$Test,
    [switch]$Export,
    [switch]$Windows
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$trackerProject = Join-Path $root "tracker\Rosinante.Tracker\Rosinante.Tracker.csproj"
$trackerArtifact = Join-Path $root "tracker\artifacts\Rosinante.Tracker.dll"
$gameSolution = Join-Path $root "Rosinante.sln"
$testsProject = Join-Path $root "tracker\Rosinante.Tracker.Tests\Rosinante.Tracker.Tests.csproj"
$exportDir = Join-Path $root "build\windows"
$exportExe = Join-Path $exportDir "Rosinante.exe"

if ([string]::IsNullOrWhiteSpace($GodotPath)) {
    $GodotPath = $env:GODOT_CONSOLE
}
if ([string]::IsNullOrWhiteSpace($GodotPath)) {
    $GodotPath = "C:\Program Files\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
}
if (-not (Test-Path -LiteralPath $GodotPath)) {
    throw "Godot console executable not found: '$GodotPath'. Pass -GodotPath or set GODOT_CONSOLE."
}

function Invoke-Step {
    param(
        [Parameter(Mandatory = $true)][string]$Label,
        [Parameter(Mandatory = $true)][scriptblock]$Command
    )

    Write-Host ""
    Write-Host "==> $Label" -ForegroundColor Cyan
    & $Command
    if ($LASTEXITCODE -ne 0) {
        throw "$Label failed with exit code $LASTEXITCODE."
    }
}

Push-Location $root
try {
    if ($SkipTracker) {
        if (-not (Test-Path -LiteralPath $trackerArtifact)) {
            throw "Tracker artifact is missing: '$trackerArtifact'. Run without -SkipTracker."
        }
        Write-Host "==> Skipping tracker build (artifact present)." -ForegroundColor DarkGray
    }
    else {
        # The game references tracker/artifacts/Rosinante.Tracker.dll. The
        # artifact is copied only for Release builds, so always build it Release.
        Invoke-Step "Build tracker (Release artifact)" {
            dotnet build $trackerProject -c Release
        }
    }

    Invoke-Step "Build game ($Configuration)" {
        dotnet build $gameSolution -c $Configuration
    }

    if (-not $SkipImport) {
        Invoke-Step "Import Godot assets" {
            & $GodotPath --headless --import --path $root
        }
    }

    if ($Test) {
        Invoke-Step "Run managed tracker tests" {
            dotnet test $testsProject -c $Configuration
        }

        Invoke-Step "Run Godot smoke tests" {
            & $GodotPath --headless --path $root res://scenes/tests/SmokeTests.tscn
        }
    }

    if ($Export -or $Windows) {
        if (-not (Test-Path -LiteralPath $exportDir)) {
            New-Item -ItemType Directory -Path $exportDir -Force | Out-Null
        }

        Invoke-Step "Export Windows release to build/windows" {
            & $GodotPath --headless --path $root --export-release "Windows Desktop" $exportExe
        }

        if (Test-Path -LiteralPath $exportExe) {
            $pck = [System.IO.Path]::ChangeExtension($exportExe, ".pck")
            if (Test-Path -LiteralPath $pck) {
                $pckMb = [Math]::Round((Get-Item -LiteralPath $pck).Length / 1MB, 2)
                Write-Host ""
                Write-Host "Windows build: $exportExe" -ForegroundColor Green
                Write-Host "PCK: $pck ($pckMb MB)" -ForegroundColor Green
            }
        }
    }

    Write-Host ""
    Write-Host "Build complete." -ForegroundColor Green
}
finally {
    Pop-Location
}
