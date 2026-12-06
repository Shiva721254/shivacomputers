# Deploys SC-BMS to STRATO (boekhouding.shivacomputers.nl).
# Run from products/bookkeeping in PowerShell:   .\tools\deploy.ps1   (first time: .\tools\deploy.ps1 -First)
# You are asked for the SSH password twice (upload, then install). Nothing is stored.
#
# Server layout (in the SSH home folder):
#   scbms/releases/<timestamp>/   one folder per deploy (kept for instant rollback)
#   scbms/shared/.env             database settings, created on the first deploy
#   scbms/current -> releases/<newest>   the subdomain points to scbms/current/public

param(
    [string]$Server = "59923623.ssh.w1.strato.hosting",
    [string]$User = "stu45915271",
    [string]$Php = "php",
    [switch]$First,
    [string]$CreateUser = "",
    [string]$DbHost = "database-5022031213.webspace-host.com",
    [string]$DbName = "dbs16400708",
    [string]$DbUser = "dbu4264136",
    [switch]$AllowAnyBranch
)
$ErrorActionPreference = "Stop"
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$envFile = "dist\.env.production"

function New-EnvFile {
    Write-Host "First deploy: database $DbName on $DbHost (user $DbUser)."
    $secure = Read-Host "Database password (right-click to paste)" -AsSecureString
    $plain = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
    "APP_ENV=production`nDB_DSN=mysql:host=$DbHost;dbname=$DbName;charset=utf8mb4`nDB_USER=$DbUser`nDB_PASSWORD=$plain`n" |
        Set-Content -NoNewline -Encoding ascii $envFile
}

# Refuse to deploy anything but the latest main with no local changes (6 Dec 2026: an old checkout was deployed).
if (-not $AllowAnyBranch) {
    git fetch --quiet origin main
    if ($LASTEXITCODE -ne 0) { throw "git fetch failed - check your internet connection." }
    $head = (git rev-parse HEAD).Trim()
    $latest = (git rev-parse origin/main).Trim()
    if ($head -ne $latest) { throw "This folder is not on the latest main ($($head.Substring(0,7)) vs $($latest.Substring(0,7))). Run: git checkout main; git pull origin main" }
    if (git status --porcelain -- .) { throw "There are uncommitted changes in products/bookkeeping. Commit or discard them first." }
    Write-Host "Deploying main at $($head.Substring(0,7))."
}

Write-Host "1/4 Building the release..."
if (Test-Path dist) { Remove-Item -Recurse -Force dist }
docker build --target release --output dist .
tar -czf dist\scbms.tgz -C dist\scbms .

$first = $First.IsPresent
if ($first) { New-EnvFile }
$uploads = @("dist\scbms.tgz") + $(if ($first) { @($envFile) } else { @() })

Write-Host "2/4 Uploading (SSH password)..."
scp $uploads "${User}@${Server}:"
if ($LASTEXITCODE -ne 0) { throw "Upload failed." }

Write-Host "3/4 Installing on the server (SSH password)..."
$remote = @(
    "set -e",
    "mkdir -p scbms/releases/$stamp scbms/shared",
    "tar -xzf scbms.tgz -C scbms/releases/$stamp",
    "if [ -f .env.production ] && grep -q DB_DSN .env.production; then mv .env.production scbms/shared/.env; chmod 600 scbms/shared/.env; fi",
    "rm -f .env.production scbms.tgz",
    "ln -sfn ../../shared/.env scbms/releases/$stamp/.env",
    "cd scbms/releases/$stamp && $Php -d display_errors=stderr bin/console.php migrate && cd ~",
    "ln -sfn releases/$stamp scbms/current",
    $(if ($CreateUser) { "cd scbms/releases/$stamp && stty -echo && $Php -d display_errors=stderr bin/console.php create-user $CreateUser; stty echo; cd ~" } else { "true" }),
    "echo Deployed $stamp"
) -join " && "
ssh -t "$User@$Server" $remote
if ($LASTEXITCODE -ne 0) { throw "Install on the server failed - nothing was switched. Send the output above to Claude." }

if (Test-Path $envFile) { Remove-Item -Force $envFile }
Write-Host "4/4 Done. Release $stamp is uploaded but NOT live yet."
Write-Host "Go live: STRATO > Domeinen > boekhouding.shivacomputers.nl > Forward intern > scbms/releases/$stamp/public (or ask Claude)."
