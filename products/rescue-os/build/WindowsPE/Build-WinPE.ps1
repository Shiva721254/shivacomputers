#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Builds the Shiva Rescue OS Windows PE image (roadmap phase 05).

.DESCRIPTION
    Runs on the development workstation with the Windows ADK and the WinPE add-on installed
    (build-time dependency only; neither is copied to the rescue drive).

    Steps: copype -> mount boot.wim -> add optional components -> add drivers -> add the
    Shiva PE agent and configuration -> unmount/commit -> MakeWinPEMedia /ISO.

    STATUS: written against the documented ADK commands but NOT YET RUN. Run it on a test workstation
    first, and record the result in docs/test-results/ before relying on it (release gate G2).

.PARAMETER WorkDir
    Working folder (default build\WindowsPE\work). Deleted and recreated.

.PARAMETER DriverDir
    Optional folder with storage and network drivers (.inf) to inject, e.g. Intel VMD/RST.

.PARAMETER AgentDir
    Optional folder with the Shiva PE agent (ADR-0008, decided in Release 2).

.EXAMPLE
    .\build\WindowsPE\Build-WinPE.ps1 -DriverDir .\drivers\winpe\amd64
#>
[CmdletBinding()]
param(
    [string] $WorkDir = (Join-Path $PSScriptRoot 'work'),
    [string] $DriverDir,
    [string] $AgentDir,
    [string] $OutputIso = (Join-Path $PSScriptRoot '..\..\out\shiva-rescue-winpe-amd64.iso')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$adk = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\Assessment and Deployment Kit'
$peRoot = Join-Path $adk 'Windows Preinstallation Environment'
$ocDir = Join-Path $peRoot 'amd64\WinPE_OCs'
$deploymentTools = Join-Path $adk 'Deployment Tools\DandISetEnv.bat'

if (-not (Test-Path $ocDir)) {
    throw "Windows ADK WinPE add-on not found at $peRoot. Install the ADK and the WinPE add-on first."
}

# Optional components in dependency order. WinPE-WMI must precede WinPE-NetFx;
# WinPE-SecureStartup is needed for BitLocker status and unlock with an authorized recovery key.
$components = @(
    'WinPE-WMI',
    'WinPE-NetFx',
    'WinPE-Scripting',
    'WinPE-PowerShell',
    'WinPE-StorageWMI',
    'WinPE-DismCmdlets',
    'WinPE-SecureStartup',
    'WinPE-EnhancedStorage'
)

function Invoke-Checked([string] $File, [string[]] $Arguments) {
    Write-Host "> $File $($Arguments -join ' ')"
    & $File @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$File failed with exit code $LASTEXITCODE" }
}

# copype and MakeWinPEMedia are batch files that need the ADK environment.
function Invoke-AdkBatch([string] $Command) {
    Write-Host "> $Command"
    cmd.exe /c "`"$deploymentTools`" && $Command"
    if ($LASTEXITCODE -ne 0) { throw "ADK command failed: $Command" }
}

if (Test-Path $WorkDir) { Remove-Item $WorkDir -Recurse -Force }
Invoke-AdkBatch "copype amd64 `"$WorkDir`""

$mount = Join-Path $WorkDir 'mount'
$wim = Join-Path $WorkDir 'media\sources\boot.wim'
Invoke-Checked dism.exe @('/Mount-Image', "/ImageFile:$wim", '/Index:1', "/MountDir:$mount")

try {
    foreach ($component in $components) {
        Invoke-Checked dism.exe @('/Image:' + $mount, '/Add-Package', "/PackagePath:$(Join-Path $ocDir "$component.cab")")
        $language = Join-Path $ocDir "en-us\$($component)_en-us.cab"
        if (Test-Path $language) {
            Invoke-Checked dism.exe @('/Image:' + $mount, '/Add-Package', "/PackagePath:$language")
        }
    }

    if ($DriverDir) {
        Invoke-Checked dism.exe @('/Image:' + $mount, '/Add-Driver', "/Driver:$DriverDir", '/Recurse')
    }

    $shiva = Join-Path $mount 'Shiva'
    New-Item -ItemType Directory -Force -Path (Join-Path $shiva 'Configuration\workflows') | Out-Null
    Copy-Item (Join-Path $PSScriptRoot '..\..\configuration\*.json') (Join-Path $shiva 'Configuration')
    Copy-Item (Join-Path $PSScriptRoot '..\..\workflows\*.json') (Join-Path $shiva 'Configuration\workflows')
    if ($AgentDir) {
        Copy-Item (Join-Path $AgentDir '*') $shiva -Recurse
    }

    # startnet.cmd: initialize networking and show where the agent lives. No automatic repair runs.
    $startnet = Join-Path $mount 'Windows\System32\startnet.cmd'
    @(
        'wpeinit',
        'echo Shiva Rescue OS - Windows PE',
        'echo Read-only by default. Repairs need an approved action.',
        'cd /d X:\Shiva'
    ) | Set-Content -Path $startnet -Encoding ascii

    Invoke-Checked dism.exe @('/Unmount-Image', "/MountDir:$mount", '/Commit')
}
catch {
    Write-Warning 'Build failed; discarding the mounted image.'
    & dism.exe /Unmount-Image "/MountDir:$mount" /Discard | Out-Null
    throw
}

New-Item -ItemType Directory -Force -Path (Split-Path $OutputIso) | Out-Null
Invoke-AdkBatch "MakeWinPEMedia /ISO /F `"$WorkDir`" `"$OutputIso`""
Get-FileHash $OutputIso -Algorithm SHA256 | Format-List
Write-Host "Done: $OutputIso"
