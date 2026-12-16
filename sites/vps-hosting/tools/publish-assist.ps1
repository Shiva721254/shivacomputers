# Publishes a Shiva Assist release on the VPS in the safe order (replaces the old SFTP upload to STRATO).
# 1. every versioned file, 2. releases.json LAST (from then on the setup offers the new version),
# 3. the site's data/releases.json (from then on the download page shows the button).
# Each manifest is uploaded under a temporary name and then renamed, so nobody ever reads a half file.
# Run from the repository folder after the release PR with data-releases-entry.json is merged into main:
#   .\sites\vps-hosting\tools\publish-assist.ps1 -Artifact C:\Users\shiva\Downloads\website-upload-0.3.0

param(
    [Parameter(Mandatory = $true)] [string]$Artifact,
    [string]$Server = "shiva@31.70.201.179"
)
$ErrorActionPreference = "Stop"
$source = Join-Path $Artifact "public\downloads\shiva-assist"
$siteManifest = "sites\assist-site\data\releases.json"
$remote = "/srv/web/assist-site"
if (-not (Test-Path (Join-Path $source "releases.json"))) { throw "No releases.json in $source. Unzip the website-upload artifact first." }
if (-not (Test-Path $siteManifest)) { throw "Run this from the repository folder." }

function Send-Atomically([string]$File, [string]$Target) {
    scp $File "${Server}:$Target.new"
    if ($LASTEXITCODE -ne 0) { throw "Upload of $File failed. Nothing was switched." }
    ssh $Server "mv -f '$Target.new' '$Target'"
    if ($LASTEXITCODE -ne 0) { throw "Switching $Target failed." }
}

Write-Host "1/3 Versioned files (existing published files are never overwritten)..."
$files = Get-ChildItem $source -File | Where-Object { $_.Name -ne "releases.json" }
foreach ($file in $files) {
    ssh $Server "test ! -e '$remote/downloads/$($file.Name)' -o '$($file.Name)' = 'ShivaAssistSetup.exe'"
    if ($LASTEXITCODE -ne 0) { Write-Host "   kept existing $($file.Name)"; continue }
    Send-Atomically $file.FullName "$remote/downloads/$($file.Name)"
}
Write-Host "2/3 releases.json (the setup now offers the new version)..."
Send-Atomically (Join-Path $source "releases.json") "$remote/downloads/releases.json"
Write-Host "3/3 data/releases.json (the download page now shows the button)..."
Send-Atomically $siteManifest "$remote/data/releases.json"
Write-Host "Done. Check https://assist.shivacomputers.nl/en/download and /downloads/shiva-assist/releases.json"
