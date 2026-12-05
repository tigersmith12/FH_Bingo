#!/usr/bin/env pwsh
param(
    [Parameter(Mandatory=$false)]
    [string]$GameInstallPath = "E:\SteamLibrary\steamapps\steamapps\common\theFisher Online",

    [Parameter(Mandatory=$false)]
    [string]$Branch = "arena/815c6e5f-fh-bingo"
)

$ErrorActionPreference = "Stop"

Write-Host "=== FH Bingo Build & Deploy ===" -ForegroundColor Cyan
Write-Host "Branch: $Branch" -ForegroundColor Gray
Write-Host "Game path: $GameInstallPath" -ForegroundColor Gray
Write-Host ""

# 1. Pull latest from the intended branch without creating a merge commit.
# --ff-only either updates cleanly or stops with an explanation; it never opens
# Vim to ask for a merge-commit message.
$currentBranch = (git branch --show-current).Trim()
if ($LASTEXITCODE -ne 0) { throw "Could not determine the current Git branch" }
if ($currentBranch -ne $Branch) {
    throw "This checkout is on '$currentBranch', but deploy.ps1 is set for '$Branch'. Run: git switch $Branch"
}

Write-Host "[1/4] git pull --ff-only origin $Branch ..." -ForegroundColor Yellow
git pull --ff-only origin $Branch
if ($LASTEXITCODE -ne 0) {
    throw "Git could not fast-forward safely. If a merge is in progress, run: git merge --abort"
}

# 2. Check the game and MelonLoader files before invoking the compiler. Missing
# assemblies otherwise create a long, misleading stream of C# "type not found"
# errors even though the bingo source itself is not the problem.
Write-Host "`n[2/4] Checking Fisher Online and MelonLoader files ..." -ForegroundColor Yellow
if (-not (Test-Path -LiteralPath $GameInstallPath -PathType Container)) {
    throw "Fisher Online folder not found: $GameInstallPath`nPass its real location with: .\deploy.ps1 -GameInstallPath 'C:\path\to\theFisher Online'"
}

$melonLoaderRoot = Join-Path -Path $GameInstallPath -ChildPath "MelonLoader"
$net6Root = Join-Path -Path $melonLoaderRoot -ChildPath "net6"
$il2CppRoot = Join-Path -Path $melonLoaderRoot -ChildPath "Il2CppAssemblies"
$requiredAssemblies = @(
    (Join-Path -Path $il2CppRoot -ChildPath "Il2Cppmscorlib.dll")
    (Join-Path -Path $il2CppRoot -ChildPath "UnityEngine.CoreModule.dll")
    (Join-Path -Path $il2CppRoot -ChildPath "UnityEngine.UI.dll")
    (Join-Path -Path $il2CppRoot -ChildPath "UnityEngine.UIModule.dll")
    (Join-Path -Path $il2CppRoot -ChildPath "UnityEngine.TextRenderingModule.dll")
    (Join-Path -Path $il2CppRoot -ChildPath "UnityEngine.InputLegacyModule.dll")
    (Join-Path -Path $il2CppRoot -ChildPath "UnityEngine.ImageConversionModule.dll")
    (Join-Path -Path $net6Root -ChildPath "MelonLoader.dll")
    (Join-Path -Path $net6Root -ChildPath "0Harmony.dll")
    (Join-Path -Path $net6Root -ChildPath "Il2CppInterop.Runtime.dll")
)
$missingAssemblies = @($requiredAssemblies | Where-Object { -not (Test-Path -LiteralPath $_ -PathType Leaf) })

if ($missingAssemblies.Count -gt 0) {
    if (-not (Test-Path -LiteralPath $melonLoaderRoot -PathType Container)) {
        throw "MelonLoader is not installed in this Fisher Online folder.`nInstall MelonLoader 0.6 or newer, then launch Fisher Online once."
    }
    if (-not (Test-Path -LiteralPath (Join-Path -Path $net6Root -ChildPath "MelonLoader.dll") -PathType Leaf)) {
        throw "MelonLoader's net6 runtime is missing. This mod requires MelonLoader 0.6 or newer (not the older net35-only layout)."
    }
    if (-not (Test-Path -LiteralPath (Join-Path -Path $il2CppRoot -ChildPath "UnityEngine.CoreModule.dll") -PathType Leaf)) {
        throw "MelonLoader has not generated Il2CppAssemblies yet. Launch Fisher Online once with MelonLoader installed, let it reach the main menu, then close the game and rerun deploy.ps1."
    }

    $missingList = $missingAssemblies -join "`n - "
    throw "Required MelonLoader files are missing:`n - $missingList"
}

# 3. Build
Write-Host "`n[3/4] dotnet build ..." -ForegroundColor Yellow
dotnet build mod/FH_Bingo.csproj -c Release -p:GameInstallPath="$GameInstallPath"
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

# 4. Copy DLL to game Mods folder
# Build output is redirected outside the repo by mod/Directory.Build.props, so
# nothing binary ever lands in the source tree (agents can't choke on it).
$buildRoot = if ($env:LOCALAPPDATA) { Join-Path $env:LOCALAPPDATA "FH_Bingo\build" } else { Join-Path $PSScriptRoot ".build" }
$dllSrc = Join-Path -Path $buildRoot -ChildPath "FH_Bingo/bin/Release/net6.0/FH_Bingo.dll"
$dllDst = Join-Path -Path $GameInstallPath -ChildPath "Mods/FH_Bingo.dll"

if (-not (Test-Path $dllSrc)) {
    throw "Built DLL not found at: $dllSrc"
}

Write-Host "`n[4/4] Copy-Item $dllSrc -> $dllDst" -ForegroundColor Yellow
Copy-Item $dllSrc $dllDst -Force
if ($LASTEXITCODE -ne 0) { throw "Copy-Item failed" }

Write-Host "`n=== Deploy complete! Launch the game to test. ===" -ForegroundColor Green
