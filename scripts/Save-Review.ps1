#Requires -Version 7.0
<#
.SYNOPSIS
Saves the review that Claude returned to a file. Fails if there is no review.
#>
[CmdletBinding()]
param(
    # The structured output of Claude, empty if Claude failed.
    [AllowEmptyString()] [string] $Review,

    [Parameter(Mandatory)] [string] $OutputFile
)

$ErrorActionPreference = 'Stop'

if (-not $Review) {
    Write-Output '::error::Claude did not return a review.'
    exit 1
}

Set-Content -LiteralPath $OutputFile -Value $Review
