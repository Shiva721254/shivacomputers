# Runs a website command on the STRATO VPS from your Windows PC (SSH key login, no password).
# Run from the repository folder (Desktop\Project\ShivaComputers) in PowerShell, for example:
#   .\sites\vps-hosting\tools\site.ps1 deploy main-web       latest main, checked, auto-rollback on failure
#   .\sites\vps-hosting\tools\site.ps1 rollback main-web     previous version again (under a minute)
#   .\sites\vps-hosting\tools\site.ps1 go-live rescue-site   real hostname on, after its DNS points at the VPS
#   .\sites\vps-hosting\tools\site.ps1 status
# Nothing here changes DNS or mail. Deploy only after the release PR (develop -> main) is merged.

param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet("deploy", "rollback", "go-live", "go-dark", "status", "backup")]
    [string]$Action,
    [Parameter(Position = 1)]
    [ValidateSet("main-web", "assist-site", "rescue-site")]
    [string]$Site,
    [string]$SourceRepo = "",
    [string]$SourceCommit = "",
    [string]$Server = "shiva@31.70.201.179"
)
$ErrorActionPreference = "Stop"

$needsSite = $Action -notin @("status", "backup")
if ($needsSite -and -not $Site) { throw "Name the site: main-web, assist-site or rescue-site." }
if (($SourceRepo -or $SourceCommit) -and $Action -ne "deploy") { throw "-SourceRepo and -SourceCommit are only valid with deploy." }
if ($SourceRepo -xor $SourceCommit) { throw "Provide both -SourceRepo and -SourceCommit." }
if ($SourceCommit -and $SourceCommit -notmatch '^[0-9a-f]{40}$') { throw "-SourceCommit must be a 40-character lowercase hex SHA." }

switch ($Action) {
    "go-dark" { $command = "/srv/web/bin/site-go-live $Site --off" }
    "status"  { $command = "/srv/web/bin/site-status" }
    "backup"  { $command = "/srv/web/bin/site-backup" }
    "deploy"  {
        $command = "/srv/web/bin/site-deploy $Site"
        if ($SourceRepo) { $command += " --source-repo '$SourceRepo' --source-commit $SourceCommit" }
    }
    default   { $command = "/srv/web/bin/site-$Action $Site" }
}

Write-Host "On the VPS: $command"
ssh $Server $command
if ($LASTEXITCODE -ne 0) { throw "The VPS reported a problem (see the lines above)." }
Write-Host "Done."
