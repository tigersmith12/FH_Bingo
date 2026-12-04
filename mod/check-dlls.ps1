#!/usr/bin/env pwsh
param(
    [Parameter(Mandatory=$true)]
    [string]$GameInstallPath
)

Write-Host "=== DLL Reference Check for FH_BingoMod ===" -ForegroundColor Cyan
Write-Host "Game path: $GameInstallPath" -ForegroundColor Gray
Write-Host ""

$il2cppDir = Join-Path $GameInstallPath "MelonLoader\Il2CppAssemblies"
$net6Dir   = Join-Path $GameInstallPath "MelonLoader\net6"
$userLibsDir = Join-Path $GameInstallPath "MelonLoader\UserLibs"

function Check-Dll($path, $name) {
    if (Test-Path $path) {
        $size = (Get-Item $path).Length / 1KB
        Write-Host "  [OK]  $name  ($size KB)" -ForegroundColor Green
    } else {
        Write-Host "  [MISSING] $name" -ForegroundColor Red
    }
}

Write-Host "--- Il2CppAssemblies ---" -ForegroundColor Yellow
Check-Dll (Join-Path $il2cppDir "Il2Cppmscorlib.dll") "Il2Cppmscorlib.dll"
Check-Dll (Join-Path $il2cppDir "UnityEngine.CoreModule.dll") "UnityEngine.CoreModule.dll"
Check-Dll (Join-Path $il2cppDir "UnityEngine.UI.dll") "UnityEngine.UI.dll"
Check-Dll (Join-Path $il2cppDir "UnityEngine.UIModule.dll") "UnityEngine.UIModule.dll"
Check-Dll (Join-Path $il2cppDir "UnityEngine.TextRenderingModule.dll") "UnityEngine.TextRenderingModule.dll"
Check-Dll (Join-Path $il2cppDir "UnityEngine.InputLegacyModule.dll") "UnityEngine.InputLegacyModule.dll"
Check-Dll (Join-Path $il2cppDir "UnityEngine.EventSystems.dll") "UnityEngine.EventSystems.dll"

Write-Host ""
Write-Host "--- net6 ---" -ForegroundColor Yellow
Check-Dll (Join-Path $net6Dir "MelonLoader.dll") "MelonLoader.dll"
Check-Dll (Join-Path $net6Dir "0Harmony.dll") "0Harmony.dll"
Check-Dll (Join-Path $net6Dir "Il2CppInterop.Runtime.dll") "Il2CppInterop.Runtime.dll"

Write-Host ""
Write-Host "--- UserLibs ---" -ForegroundColor Yellow
Check-Dll (Join-Path $userLibsDir "FisherHUB.Core.dll") "FisherHUB.Core.dll"
Check-Dll (Join-Path $userLibsDir "FisherHUB.Game.dll") "FisherHUB.Game.dll"
Check-Dll (Join-Path $userLibsDir "FisherHUB.Infrastructure.dll") "FisherHUB.Infrastructure.dll"
Check-Dll (Join-Path $userLibsDir "BouncyCastle.Cryptography.dll") "BouncyCastle.Cryptography.dll"
Check-Dll (Join-Path $userLibsDir "Microsoft.Win32.SystemEvents.dll") "Microsoft.Win32.SystemEvents.dll"
Check-Dll (Join-Path $userLibsDir "System.Drawing.Common.dll") "System.Drawing.Common.dll"
Check-Dll (Join-Path $userLibsDir "System.Security.Cryptography.ProtectedData.dll") "System.Security.Cryptography.ProtectedData.dll"

Write-Host ""
Write-Host "--- Listing all files in Il2CppAssemblies ---" -ForegroundColor Yellow
if (Test-Path $il2cppDir) {
    Get-ChildItem $il2cppDir -Filter "*.dll" | ForEach-Object {
        $size = $_.Length / 1KB
        Write-Host ("  {0} ({1:F1} KB)" -f $_.Name, $size) -ForegroundColor Cyan
    }
} else {
    Write-Host "  Directory not found: $il2cppDir" -ForegroundColor Red
}

Write-Host ""
Write-Host "--- Listing all files in net6 ---" -ForegroundColor Yellow
if (Test-Path $net6Dir) {
    Get-ChildItem $net6Dir -Filter "*.dll" | ForEach-Object {
        $size = $_.Length / 1KB
        Write-Host ("  {0} ({1:F1} KB)" -f $_.Name, $size) -ForegroundColor Cyan
    }
} else {
    Write-Host "  Directory not found: $net6Dir" -ForegroundColor Red
}

Write-Host ""
Write-Host "=== Done ===" -ForegroundColor Green
