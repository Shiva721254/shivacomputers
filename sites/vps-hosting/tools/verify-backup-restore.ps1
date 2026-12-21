# Verifies a Shiva Computers VPS encrypted backup by decrypting and restoring it
# into a private, isolated local directory without touching production data.
# Run from PowerShell on the owner's Windows PC:
#   .\sites\vps-hosting\tools\verify-backup-restore.ps1
#   .\sites\vps-hosting\tools\verify-backup-restore.ps1 -Server shiva@31.70.201.179 -ReportPath .\restore-report.json
#   .\sites\vps-hosting\tools\verify-backup-restore.ps1 -LocalArchive C:\path\web.tar.gz.enc -PassphraseFile C:\path\backup.pass

param(
    [string]$Server = "shiva@31.70.201.179",
    [string]$RemoteBackupDir = "/srv/web/backups",
    [string]$RemoteKeyPath = "/srv/web/config/backup.pass",
    [string]$LocalArchive = "",
    [string]$PassphraseFile = "",
    [string]$ReportPath = "",
    [switch]$KeepEncryptedArchive
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$ExpectedPaths = @("main-web/storage", "assist-site/data", "config", "caddy/enabled", "state")

function New-PrivateDirectory {
    param([string]$Path)
    New-Item -ItemType Directory -Force -Path $Path | Out-Null
    $user = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
    icacls $Path /inheritance:r /grant:r "${user}:(OI)(CI)F" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Failed to apply private NTFS permissions to $Path" }
}

function Resolve-OpenSslBinary {
    $cmd = Get-Command openssl -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $gitOpenSsl = "C:\Program Files\Git\usr\bin\openssl.exe"
    if (Test-Path $gitOpenSsl) { return $gitOpenSsl }
    throw "OpenSSL not found. Install Git for Windows or OpenSSL and ensure it is available."
}

function Get-LatestRemoteArchive {
    param([string]$SshServer, [string]$BackupDir)
    $remoteCmd = "ls -1t '$BackupDir'/web-*.tar.gz.enc 2>/dev/null | head -n 1"
    $latest = (& ssh -o BatchMode=yes $SshServer $remoteCmd).Trim()
    if ($LASTEXITCODE -ne 0 -or -not $latest) {
        throw "Could not locate a backup archive on $SshServer in $BackupDir."
    }
    return $latest
}

function Copy-RemoteFile {
    param([string]$SshServer, [string]$RemotePath, [string]$DestinationPath)
    & scp -q -o BatchMode=yes "${SshServer}:${RemotePath}" $DestinationPath
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $DestinationPath)) {
        throw "Failed to copy $RemotePath from $SshServer."
    }
}

function Invoke-BackupDecryption {
    param([string]$OpenSslPath, [string]$EncryptedPath, [string]$KeyPath, [string]$TarGzPath)
    $firstLine = (Get-Content -Path $KeyPath -TotalCount 1)
    try {
        $env:SHIVA_BACKUP_PASS = $firstLine
        & $OpenSslPath enc -d -aes-256-cbc -pbkdf2 -in $EncryptedPath -out $TarGzPath -pass env:SHIVA_BACKUP_PASS
    } finally {
        Remove-Item Env:SHIVA_BACKUP_PASS -ErrorAction SilentlyContinue
    }
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $TarGzPath)) {
        throw "Backup decryption failed (wrong key or corrupted archive)."
    }
}

function Expand-IsolatedArchive {
    param([string]$TarGzPath, [string]$RestoreDir)
    New-Item -ItemType Directory -Force -Path $RestoreDir | Out-Null
    & tar -xzf $TarGzPath -C $RestoreDir
    if ($LASTEXITCODE -ne 0) { throw "Archive extraction failed (corrupted gzip/tar stream)." }
}

function Test-RestoredStructure {
    param([string]$RestoreDir)
    $results = @()
    foreach ($rel in $ExpectedPaths) {
        $full = Join-Path $RestoreDir ($rel -replace '/', '\')
        $exists = Test-Path $full
        $count = if ($exists) { @(Get-ChildItem -Path $full -Recurse -File -ErrorAction SilentlyContinue).Count } else { 0 }
        $results += [pscustomobject]@{ path = $rel; present = $exists; fileCount = $count }
    }
    return $results
}

function Add-Check {
    param([System.Collections.Generic.List[object]]$Checks, [string]$Name, [bool]$Passed, [string]$Detail)
    $Checks.Add([pscustomobject]@{ name = $Name; status = if ($Passed) { "PASS" } else { "FAIL" }; detail = $Detail })
}

function Write-SafeReport {
    param([object]$Report, [string]$TargetPath)
    $dir = Split-Path -Parent $TargetPath
    if ($dir) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    $Report | ConvertTo-Json -Depth 5 | Set-Content -Path $TargetPath -Encoding UTF8
    Write-Host "Backup Restore Verification: $($Report.overallStatus)"
    Write-Host "Non-sensitive report written to: $TargetPath"
}

function Acquire-Inputs {
    param([string]$WorkDir, [System.Collections.Generic.List[object]]$Checks)
    if ($LocalArchive) {
        if (-not $PassphraseFile) { throw "Provide -PassphraseFile when using -LocalArchive." }
        Add-Check $Checks "source.local-archive" (Test-Path $LocalArchive) "Archive: $(Split-Path -Leaf $LocalArchive)"
        return @{ archive = $LocalArchive; key = $PassphraseFile; pulledRemote = $false }
    }
    $remoteFile = Get-LatestRemoteArchive -SshServer $Server -BackupDir $RemoteBackupDir
    $localEnc = Join-Path $WorkDir (Split-Path -Leaf $remoteFile)
    $localKey = Join-Path $WorkDir "backup.pass"
    Copy-RemoteFile -SshServer $Server -RemotePath $remoteFile -DestinationPath $localEnc
    Copy-RemoteFile -SshServer $Server -RemotePath $RemoteKeyPath -DestinationPath $localKey
    Add-Check $Checks "source.ssh-pull" $true "Pulled $(Split-Path -Leaf $remoteFile) read-only from VPS"
    return @{ archive = $localEnc; key = $localKey; pulledRemote = $true }
}

function Remove-WorkingArtifacts {
    param([string]$WorkDir, [string]$KeepFileName)
    if (-not (Test-Path $WorkDir)) { return }
    if ($KeepEncryptedArchive -and $KeepFileName) {
        Get-ChildItem -Path $WorkDir -Exclude $KeepFileName -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
        return
    }
    Remove-Item -Path $WorkDir -Recurse -Force -ErrorAction SilentlyContinue
}

function Invoke-RestoreChecks {
    param([string]$WorkDir, [hashtable]$Meta, [System.Collections.Generic.List[object]]$Checks)
    $openssl = Resolve-OpenSslBinary
    $inputs = Acquire-Inputs -WorkDir $WorkDir -Checks $Checks
    $info = Get-Item $inputs.archive
    $Meta.archiveName = $info.Name
    $Meta.archiveBytes = $info.Length
    $Meta.archiveSha256 = (Get-FileHash -Path $inputs.archive -Algorithm SHA256).Hash
    Add-Check $Checks "integrity.non-empty-archive" ($Meta.archiveBytes -gt 0) "$($Meta.archiveBytes) bytes, SHA-256 $($Meta.archiveSha256)"

    $tarGz = Join-Path $WorkDir "decrypted.tar.gz"
    $restoreDir = Join-Path $WorkDir "restored"
    Invoke-BackupDecryption -OpenSslPath $openssl -EncryptedPath $inputs.archive -KeyPath $inputs.key -TarGzPath $tarGz
    Add-Check $Checks "integrity.openssl-decrypt" $true "AES-256-CBC PBKDF2 decryption succeeded"
    Expand-IsolatedArchive -TarGzPath $tarGz -RestoreDir $restoreDir
    Add-Check $Checks "restore.isolated-extract" $true "Extracted into isolated local staging directory"
    $Meta.structure = @(Test-RestoredStructure -RestoreDir $restoreDir)
    $allPresent = @($Meta.structure | Where-Object { -not $_.present }).Count -eq 0
    Add-Check $Checks "restore.expected-directories" $allPresent "Checked $($Meta.structure.Count) expected backup paths"
}

function New-VerificationReport {
    param([hashtable]$Meta, [System.Collections.Generic.List[object]]$Checks)
    $failed = @($Checks | Where-Object { $_.status -eq "FAIL" }).Count
    return [pscustomobject]@{
        verifiedAtUtc = (Get-Date).ToUniversalTime().ToString("o")
        mode = if ($LocalArchive) { "local-archive" } else { "vps-ssh-pull" }
        archiveName = $Meta.archiveName
        archiveBytes = $Meta.archiveBytes
        archiveSha256 = $Meta.archiveSha256
        productionModified = $false
        overallStatus = if ($failed -eq 0) { "PASS" } else { "FAIL" }
        checks = $Checks
        restoredStructure = $Meta.structure
    }
}

function Invoke-Verification {
    $runId = Get-Date -Format "yyyyMMdd-HHmmss"
    $baseDir = Join-Path $env:LOCALAPPDATA "ShivaComputers\backup-verify"
    $workDir = Join-Path $baseDir "run-$runId"
    $reportFile = if ($ReportPath) { $ReportPath } else { Join-Path $baseDir "restore-report-$runId.json" }
    $checks = [System.Collections.Generic.List[object]]::new()
    $meta = @{ archiveName = ""; archiveBytes = 0; archiveSha256 = ""; structure = @() }
    try {
        New-PrivateDirectory -Path $workDir
        Invoke-RestoreChecks -WorkDir $workDir -Meta $meta -Checks $checks
    } catch {
        Add-Check $checks "verification.error" $false $_.Exception.Message
    } finally {
        Remove-WorkingArtifacts -WorkDir $workDir -KeepFileName $meta.archiveName
    }
    $report = New-VerificationReport -Meta $meta -Checks $checks
    Write-SafeReport -Report $report -TargetPath $reportFile
    if ($report.overallStatus -ne "PASS") { exit 1 }
}

Invoke-Verification
