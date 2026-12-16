# Uploads this product site to STRATO as a NEW release folder. The live site is not touched.
# Run from this site's folder (sites/assist-site or sites/rescue-site) in PowerShell:   .\tools\deploy.ps1
# You are asked for the SSH password twice. Afterwards you switch the subdomain in the STRATO panel
# (Domeinen > subdomain > Forward intern) to <new folder>/public. The old folder stays as the rollback.
#
# Safe by design:
# - data/releases.json is copied from the live folder when it exists (the live download list wins).
# - If the live config/app.php differs from the repository version, the script shows the difference
#   and stops before you switch, so a live phone number or other setting is never lost silently.

param(
    [string]$Site = (Split-Path -Leaf (Get-Location)),          # assist-site or rescue-site
    [string]$LiveFolder = (Split-Path -Leaf (Get-Location)),    # current live folder on STRATO
    [string]$Server = "59923623.ssh.w1.strato.hosting",
    [string]$User = "stu45915271"
)
$ErrorActionPreference = "Stop"
if ($Site -notin @("assist-site", "rescue-site")) { throw "Run this from sites/assist-site or sites/rescue-site." }
$stamp = Get-Date -Format "yyyyMMdd-HHmm"
$folder = "$Site-release-$stamp"

Write-Host "1/3 Packing $Site (no tests, no vendor, no git)..."
if (Test-Path dist) { Remove-Item -Recurse -Force dist }
New-Item -ItemType Directory dist | Out-Null
$parts = @(".htaccess", "config", "public", "shiva-nav", "src", "translations", "views")
if (Test-Path data) { $parts += "data" }
tar -czf dist\site.tgz @parts
if ($LASTEXITCODE -ne 0) { throw "Packing failed." }

Write-Host "2/3 Uploading (SSH password)..."
scp dist\site.tgz "${User}@${Server}:"
if ($LASTEXITCODE -ne 0) { throw "Upload failed." }

Write-Host "3/3 Unpacking into $folder (SSH password)..."
$remote = @"
set -e
mkdir -p $folder && tar -xzf site.tgz -C $folder && rm -f site.tgz
if [ -f $LiveFolder/data/releases.json ]; then cp $LiveFolder/data/releases.json $folder/data/releases.json; echo 'Kept live data/releases.json'; fi
find $folder -type d -exec chmod 755 {} + && find $folder -type f -exec chmod 644 {} +
if [ -f $LiveFolder/config/app.php ] && ! diff -q --strip-trailing-cr $LiveFolder/config/app.php $folder/config/app.php >/dev/null; then
  echo 'WARNING: live config/app.php differs from the new one. Do NOT switch yet; send this to Claude:'
  diff --strip-trailing-cr $LiveFolder/config/app.php $folder/config/app.php || true
  exit 3
fi
[ -f $LiveFolder/config/app.php ] || echo "NOTE: live folder $LiveFolder not found; config not compared."
echo Uploaded $folder
"@
ssh "$User@$Server" ($remote -replace "`r", "")
if ($LASTEXITCODE -eq 3) { Write-Host "Stopped before switching: see the config difference above. The live site was not touched."; exit 3 }
if ($LASTEXITCODE -ne 0) { throw "Unpacking failed - the live site was not touched." }

Write-Host "Done. In STRATO switch the subdomain to $folder/public, then test the site. Rollback: switch back to $LiveFolder/public."
