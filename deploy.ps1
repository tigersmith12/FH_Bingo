#!/usr/bin/env pwsh
param(
    [Parameter(Mandatory=$false)]
    [string]$GameInstallPath = "E:\SteamLibrary\steamapps\common\theFisher Online",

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

Write-Host "[1/3] git pull --ff-only origin $Branch ..." -ForegroundColor Yellow
git pull --ff-only origin $Branch
if ($LASTEXITCODE -ne 0) {
    throw "Git could not fast-forward safely. If a merge is in progress, run: git merge --abort"
}

# 2. Build
Write-Host "`n[2/3] dotnet build ..." -ForegroundColor Yellow
dotnet build mod/FH_Bingo.csproj -c Release -p:GameInstallPath="$GameInstallPath"
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }

# 3. Copy DLL to game Mods folder
# Build output is redirected outside the repo by mod/Directory.Build.props, so
# nothing binary ever lands in the source tree (agents can't choke on it).
$buildRoot = if ($env:LOCALAPPDATA) { Join-Path $env:LOCALAPPDATA "FH_Bingo\build" } else { Join-Path $PSScriptRoot ".build" }
$dllSrc = Join-Path -Path $buildRoot -ChildPath "FH_Bingo/bin/Release/net6.0/FH_Bingo.dll"
$dllDst = Join-Path -Path $GameInstallPath -ChildPath "Mods/FH_Bingo.dll"

if (-not (Test-Path $dllSrc)) {
    throw "Built DLL not found at: $dllSrc"
}

Write-Host "`n[3/3] Copy-Item $dllSrc -> $dllDst" -ForegroundColor Yellow
Copy-Item $dllSrc $dllDst -Force
if ($LASTEXITCODE -ne 0) { throw "Copy-Item failed" }

Write-Host "`n=== Deploy complete! Launch the game to test. ===" -ForegroundColor Green
