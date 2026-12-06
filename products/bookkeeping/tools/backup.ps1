# Makes a fresh SC-BMS backup on STRATO and copies all backups and receipts to this PC.
# Run from products/bookkeeping in PowerShell:   .\tools\backup.ps1
# You are asked for the SSH password twice (backup, then download), unless an SSH key is set up.
# Backups are encrypted with BACKUP_KEY from scbms/shared/.env: keep that key in your password manager.

param(
    [string]$Server = "59923623.ssh.w1.strato.hosting",
    [string]$User = "stu45915271",
    [string]$Php = "php",
    [string]$Target = "$HOME\Documents\SC-BMS backups"
)
$ErrorActionPreference = "Stop"

Write-Host "1/2 Making a backup on the server..."
ssh "$User@$Server" "cd scbms/current && $Php -d display_errors=stderr bin/console.php backup"
if ($LASTEXITCODE -ne 0) { throw "Backup on the server failed. Send the output above to Claude." }

Write-Host "2/2 Downloading backups and receipts to $Target ..."
New-Item -ItemType Directory -Force -Path $Target | Out-Null
scp -r "${User}@${Server}:scbms/shared/backups" "${User}@${Server}:scbms/shared/documents" "$Target"
if ($LASTEXITCODE -ne 0) { throw "Download failed." }
Write-Host "Done. Your copy is in $Target"
