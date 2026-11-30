# Deploys SC-BMS to STRATO (boekhouding.shivacomputers.nl).
# Run from products/bookkeeping in PowerShell:   .\tools\deploy.ps1
# You are asked for the SSH password twice (upload, then install). Nothing is stored.
#
# Server layout (in the SSH home folder):
#   scbms/releases/<timestamp>/   one folder per deploy (kept for instant rollback)
#   scbms/shared/.env             database settings, created on the first deploy
#   scbms/current -> releases/<newest>   the subdomain points to scbms/current/public

param(
    [string]$Server = "59923623.ssh.w1.strato.hosting",
    [string]$User = "stu45915271",
    [string]$Php = "php"
)
$ErrorActionPreference = "Stop"
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$envFile = "dist\.env.production"

function New-EnvFile {
    Write-Host "First deploy: enter the database details from the STRATO panel (Databases)."
    $dbHost = Read-Host "Database host (e.g. database-5019....webspace-host.com)"
    $dbName = Read-Host "Database name (dbs...)"
    $dbUser = Read-Host "Database user (dbu...)"
    $secure = Read-Host "Database password" -AsSecureString
    $plain = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
    "APP_ENV=production`nDB_DSN=mysql:host=$dbHost;dbname=$dbName;charset=utf8mb4`nDB_USER=$dbUser`nDB_PASSWORD=$plain`n" |
        Set-Content -NoNewline -Encoding ascii $envFile
}

Write-Host "1/4 Building the release..."
if (Test-Path dist) { Remove-Item -Recurse -Force dist }
docker build --target release --output dist .
tar -czf dist\scbms.tgz -C dist\scbms .

$first = (Read-Host "Is this the first deploy? (y/n)") -eq "y"
if ($first) { New-EnvFile } else { "" | Set-Content $envFile }

Write-Host "2/4 Uploading (SSH password)..."
scp dist\scbms.tgz $envFile "${User}@${Server}:"

Write-Host "3/4 Installing on the server (SSH password)..."
$remote = @(
    "set -e",
    "mkdir -p scbms/releases/$stamp scbms/shared",
    "tar -xzf scbms.tgz -C scbms/releases/$stamp",
    "if [ -s .env.production ]; then mv .env.production scbms/shared/.env; chmod 600 scbms/shared/.env; fi",
    "rm -f .env.production scbms.tgz",
    "ln -sfn ../../shared/.env scbms/releases/$stamp/.env",
    "cd scbms/releases/$stamp && $Php bin/console.php migrate && cd ../..",
    "ln -sfn releases/$stamp scbms/current",
    "echo Deployed $stamp"
) -join " && "
ssh "$User@$Server" $remote

Remove-Item -Force $envFile
Write-Host "4/4 Done. Release $stamp is live at https://boekhouding.shivacomputers.nl"
if ($first) {
    Write-Host "Create your login once:  ssh $User@$Server `"cd scbms/current && $Php bin/console.php create-user shiva.almere@gmail.com`""
}
