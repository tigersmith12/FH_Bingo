# Start Aider for FH Bingo using OpenRouter's free model variants.
# Run from PowerShell: .\start-aider.ps1
# This does not install software, manage credentials, update Git, or deploy the mod.

$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot

if (-not (Get-Command aider -ErrorAction SilentlyContinue)) {
    Write-Host 'Aider was not found on PATH. Install or enable Aider first, then try again.' -ForegroundColor Red
    exit 1
}

Push-Location $projectRoot
try {
    Write-Host 'Starting FH Bingo Aider workspace' -ForegroundColor Cyan
    Write-Host "Project: $projectRoot"
    Write-Host 'Architect: Nemotron 3 Ultra (free, OpenRouter)'
    Write-Host 'Editor and weak model: Flint 1.1 (free, OpenRouter)'
    Write-Host 'Repository map is enabled. Automatic commits and automatic architect acceptance are disabled.'
    Write-Host 'Authentication uses your existing Aider/OpenRouter configuration; no keys are changed.'
    Write-Host 'Code and messages sent to Aider may be sent to remote model providers.'
    Write-Host 'For discussion without file edits, type /chat-mode ask after Aider starts.'
    Write-Host 'For editing, switch back with /chat-mode architect.'
    Write-Host 'The script does not build, deploy, or update your Git checkout.'
    Write-Host ''

    & aider --architect `
        --model 'openrouter/nvidia/nemotron-3-ultra-550b-a55b:free' `
        --editor-model 'openrouter/recursive/flint-v1.1:free' `
        --weak-model 'openrouter/recursive/flint-v1.1:free' `
        --no-auto-accept-architect --no-auto-commits --no-dirty-commits
    $aiderExitCode = $LASTEXITCODE
}
finally {
    Pop-Location
}

exit $aiderExitCode
