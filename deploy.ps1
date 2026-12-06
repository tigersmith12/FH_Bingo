#!/usr/bin/env pwsh
param(
    [Parameter(Mandatory=$false)]
    [string]$GameInstallPath = "",

    [Parameter(Mandatory=$false)]
    [string]$Branch = "arena/815c6e5f-fh-bingo"
)

$ErrorActionPreference = "Stop"

Write-Host "=== FH Bingo Build & Deploy ===" -ForegroundColor Cyan
Write-Host "Branch: $Branch" -ForegroundColor Gray
Write-Host ""

# Always run Git and the build from this checkout, even when the script was
# launched by its full path from another working directory.
Set-Location -LiteralPath $PSScriptRoot

function Find-FisherOnlinePaths {
    $steamRoots = New-Object 'System.Collections.Generic.List[string]'
    $libraryRoots = New-Object 'System.Collections.Generic.List[string]'
    $found = New-Object 'System.Collections.Generic.List[string]'
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

    # Steam's per-user registry value normally points at the actual Steam
    # installation, regardless of which drive or folder the player chose.
    foreach ($key in @('HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam')) {
        $entry = Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue
        if ($null -ne $entry) {
            foreach ($value in @($entry.SteamPath, $entry.InstallPath)) {
                if (-not [string]::IsNullOrWhiteSpace($value)) { $steamRoots.Add($value) }
            }
        }
    }
    foreach ($base in @(${env:ProgramFiles(x86)}, $env:ProgramFiles)) {
        if (-not [string]::IsNullOrWhiteSpace($base)) { $steamRoots.Add((Join-Path $base 'Steam')) }
    }

    foreach ($steamRoot in $steamRoots) {
        $libraryRoots.Add($steamRoot)
        $vdf = Join-Path $steamRoot 'steamapps\libraryfolders.vdf'
        if (-not (Test-Path -LiteralPath $vdf -PathType Leaf)) { continue }
        try {
            foreach ($line in [System.IO.File]::ReadAllLines($vdf)) {
                # Modern VDF uses "path"; older Steam versions use numeric
                # keys directly. Quoted Windows paths escape backslashes.
                if ($line -match '^\s*"(?:path|\d+)"\s+"((?:\\.|[^"\\])*)"\s*$') {
                    $library = $Matches[1].Replace('\\', '\').Replace('\"', '"')
                    if (-not [string]::IsNullOrWhiteSpace($library) -and [System.IO.Path]::IsPathRooted($library)) {
                        $libraryRoots.Add($library)
                    }
                }
            }
        }
        catch {
            Write-Warning "Could not read Steam library list '$vdf': $($_.Exception.Message)"
        }
    }

    # Retain the previously configured location as a fallback, including its
    # intentional double steamapps, even if Steam's registry is unavailable.
    $candidates = New-Object 'System.Collections.Generic.List[string]'
    foreach ($library in $libraryRoots) {
        foreach ($relative in @('steamapps\common\theFisher Online', 'steamapps\steamapps\common\theFisher Online')) {
            $candidates.Add((Join-Path $library $relative))
        }
    }
    $candidates.Add('E:\SteamLibrary\steamapps\steamapps\common\theFisher Online')
    $candidates.Add('E:\SteamLibrary\steamapps\common\theFisher Online')

    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Container) {
            $resolved = (Resolve-Path -LiteralPath $candidate).Path
            if ($seen.Add($resolved)) { $found.Add($resolved) }
        }
    }
    return $found.ToArray()
}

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
if ([string]::IsNullOrWhiteSpace($GameInstallPath)) {
    if (-not [string]::IsNullOrWhiteSpace($env:FH_Bingo_GamePath)) {
        if (Test-Path -LiteralPath $env:FH_Bingo_GamePath -PathType Container) {
            $GameInstallPath = $env:FH_Bingo_GamePath
            Write-Host "Using FH_Bingo_GamePath environment variable." -ForegroundColor Gray
        }
        else {
            Write-Warning "FH_Bingo_GamePath points to a missing folder: $env:FH_Bingo_GamePath. Searching Steam libraries instead."
        }
    }
    if ([string]::IsNullOrWhiteSpace($GameInstallPath)) {
        $matches = @(Find-FisherOnlinePaths)
        if ($matches.Count -eq 0) {
            throw "Could not find Fisher Online in the configured Steam libraries.`nPass the game folder explicitly: .\deploy.ps1 -GameInstallPath 'C:\path\to\theFisher Online'"
        }
        if ($matches.Count -gt 1) {
            $choices = $matches -join "`n - "
            throw "Found more than one Fisher Online folder:`n - $choices`nChoose the correct installation with: .\deploy.ps1 -GameInstallPath 'C:\path\to\theFisher Online'"
        }
        $GameInstallPath = $matches[0]
    }
}
Write-Host "Game path: $GameInstallPath" -ForegroundColor Gray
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
