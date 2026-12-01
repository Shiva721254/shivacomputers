# Deploys the website shivacomputers.nl to STRATO (Option B: new release folder, then switch).
# Run from sites/main-web in PowerShell:   .\tools\deploy.ps1
# You are asked for the SSH password twice. Afterwards Claude switches the domain
# in the STRATO panel to Shivacomputers/shivacomputers-release-<stamp>/public.
# The previous release folder stays as the rollback; shared storage is never touched.

param(
    [string]$Server = "59923623.ssh.w1.strato.hosting",
    [string]$User = "stu45915271"
)
$ErrorActionPreference = "Stop"
$stamp = Get-Date -Format "yyyyMMdd-HHmm"
$folder = "Shivacomputers/shivacomputers-release-$stamp"

Write-Host "1/3 Building the release (production packages only)..."
if (Test-Path dist) { Remove-Item -Recurse -Force dist }
New-Item -ItemType Directory dist | Out-Null
docker run --rm -v "${PWD}:/app" -w /app composer:2 install --no-dev --optimize-autoloader --no-interaction --no-progress --ignore-platform-reqs
if ($LASTEXITCODE -ne 0) { throw "Composer install failed." }
tar -czf dist\website.tgz .htaccess config data public shiva-nav src translations vendor

Write-Host "2/3 Uploading (SSH password)..."
scp dist\website.tgz "${User}@${Server}:"
if ($LASTEXITCODE -ne 0) { throw "Upload failed." }

Write-Host "3/3 Unpacking on the server (SSH password)..."
$remote = "set -e && mkdir -p $folder && tar -xzf website.tgz -C $folder && rm -f website.tgz && " +
    "find $folder -type d -exec chmod 755 {} + && find $folder -type f -exec chmod 644 {} + && echo Uploaded $folder"
ssh "$User@$Server" $remote
if ($LASTEXITCODE -ne 0) { throw "Unpacking failed - the live site was not touched." }

Write-Host "Done. Tell Claude: switch shivacomputers.nl to $folder/public"
