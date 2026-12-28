#Requires -Version 7.0
<#
.SYNOPSIS
Checks that a pull request can be reviewed and passes its number and head commit to the next steps.

.DESCRIPTION
Drafts, pull requests from forks and pull requests that are not open are not reviewed: the script fails for them.
Runs in GitHub Actions: needs GH_TOKEN and writes the outputs "number" and "head_sha".
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [int] $PullRequestNumber
)

$ErrorActionPreference = 'Stop'

$json = gh pr view $PullRequestNumber --repo $env:GITHUB_REPOSITORY --json number,state,isDraft,headRefOid,isCrossRepository
if ($LASTEXITCODE -ne 0) {
    Write-Output "::error::Pull request #$PullRequestNumber could not be read."
    exit 1
}
$pr = $json | ConvertFrom-Json

if ($pr.state -ne 'OPEN') {
    Write-Output "::error::Pull request #$($pr.number) is $($pr.state), only open pull requests are reviewed."
    exit 1
}
if ($pr.isDraft) {
    Write-Output "::error::Pull request #$($pr.number) is a draft, drafts are not reviewed."
    exit 1
}
if ($pr.isCrossRepository) {
    Write-Output "::error::Pull request #$($pr.number) comes from a fork, which is not reviewed."
    exit 1
}

Add-Content -Path $env:GITHUB_OUTPUT -Value "number=$($pr.number)"
Add-Content -Path $env:GITHUB_OUTPUT -Value "head_sha=$($pr.headRefOid)"
