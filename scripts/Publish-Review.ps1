#Requires -Version 7.0
<#
.SYNOPSIS
Publishes the results of all review skills as one review of a pull request.

.DESCRIPTION
Reads one JSON file per skill, named after the skill. If GitHub rejects the positions of the inline comments,
publishes the comments in the summary instead.
Runs in GitHub Actions: needs GH_TOKEN with write access to pull requests.
#>
[CmdletBinding()]
param(
    # The folder with the results of the skills.
    [Parameter(Mandatory)] [string] $ReviewsFolder,

    [Parameter(Mandatory)] [int] $PullRequestNumber,

    # The reviewed commit.
    [Parameter(Mandatory)] [string] $HeadSha,

    # The common result of the review jobs: anything except "success" marks the review as incomplete.
    [Parameter(Mandatory)] [string] $ReviewResult
)

$ErrorActionPreference = 'Stop'

$files = @(Get-ChildItem $ReviewsFolder -Filter '*.json' -ErrorAction SilentlyContinue | Sort-Object Name)
if ($files.Count -eq 0) {
    Write-Output "::error::No skill returned a review."
    exit 1
}
$reviews = @(foreach ($file in $files) {
    Get-Content $file -Raw | ConvertFrom-Json | Add-Member skill $file.BaseName -PassThru
})

$comments = @(foreach ($c in $reviews.comments) {
    $comment = [ordered]@{ path = $c.path; line = $c.line; side = 'RIGHT'; body = $c.body }
    if ($c.start_line -and $c.start_line -lt $c.line) {
        $comment.start_line = $c.start_line
        $comment.start_side = 'RIGHT'
    }
    $comment
})

# GitHub can save the review and still answer with an error, for example 502.
function Test-ReviewSaved([datetime] $StartedAt) {
    Start-Sleep -Seconds 10
    $reviews = gh api "repos/$($env:GITHUB_REPOSITORY)/pulls/$PullRequestNumber/reviews" --paginate --slurp | ConvertFrom-Json
    $saved = $reviews | ForEach-Object { $_ } | Where-Object {
        $_.user.login -eq 'github-actions[bot]' -and $_.commit_id -eq $HeadSha -and $_.submitted_at -ge $StartedAt
    }
    return @($saved).Count -gt 0
}

# Returns 'ok', 'unprocessable' for HTTP 422 or 'failed' for any other error.
# The event is always COMMENT: the review never approves or blocks the pull request.
function Send-Review([string] $Body, [object[]] $InlineComments) {
    $payload = [ordered]@{
        commit_id = $HeadSha
        event     = 'COMMENT'
        body      = $Body
        comments  = $InlineComments
    } | ConvertTo-Json -Depth 5
    # The clocks of GitHub and the runner can differ a little.
    $startedAt = [datetime]::UtcNow.AddSeconds(-5)
    $output = $payload | gh api "repos/$($env:GITHUB_REPOSITORY)/pulls/$PullRequestNumber/reviews" --method POST --input - 2>&1
    if ($LASTEXITCODE -eq 0) { return 'ok' }
    $output | ForEach-Object { Write-Host "$_" }
    if ("$output" -match 'HTTP 422') { return 'unprocessable' }
    if (Test-ReviewSaved $startedAt) {
        Write-Host "::warning::GitHub answered with an error, but the review is published."
        return 'ok'
    }
    return 'failed'
}

$coverage = foreach ($c in $reviews.coverage) {
    $gap = if ($c.not_checked) { " Not checked: $($c.not_checked)" } else { '' }
    "- **$($c.skill):** $($c.checked)$gap"
}
$sections = @(foreach ($review in $reviews) { "### $($review.skill)`n`n$($review.summary)" })
if ($ReviewResult -ne 'success') {
    $sections = @("**This review is incomplete:** some skills failed, see the checks of the pull request.") + $sections
}
$summary = ($sections + @("<details><summary>What was checked</summary>", ($coverage -join "`n"), "</details>")) -join "`n`n"

$result = Send-Review $summary $comments
if ($result -eq 'ok') { exit 0 }

# GitHub answers 422 for the whole review when a comment points outside the diff.
# Any other error, or a review without inline comments, has nothing to move.
if ($result -ne 'unprocessable' -or $comments.Count -eq 0) {
    Write-Output "::error::GitHub did not accept the review."
    exit 1
}

Write-Output "::warning::GitHub rejected the inline comment positions, so the comments are posted in the summary."
$moved = foreach ($c in $comments) {
    $lines = if ($c.Contains('start_line')) { "$($c.start_line)-$($c.line)" } else { "$($c.line)" }
    "**$($c.path):$lines**`n`n$($c.body)"
}
$note = 'Suggestions in these comments cannot be applied from the summary.'
$body = (@($summary, '---', '**Comments that could not be placed on lines:**', $note) + $moved) -join "`n`n"
if ((Send-Review $body @()) -ne 'ok') {
    Write-Output "::error::GitHub did not accept the review."
    exit 1
}

exit 0
