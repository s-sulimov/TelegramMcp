#Requires -Version 7.0
<#
.SYNOPSIS
Checks the files written for AI agents: AGENTS.md, the documents in docs, and the skills and prompts in .agents.

.DESCRIPTION
Checks what does not need a language model:
- relative links, their anchors and the .md files mentioned in the text exist, including the letter case;
- every skill has a SKILL.md with a valid name and description;
- every pr-review-* skill is linked from the pr-review skill, and every other file of a skill is linked too;
- every feature has its own folder with a spec.md in docs/specs, and the map docs/SPEC.md links to every spec;
- the ARCH-N rules are defined once, and every mentioned rule is defined;
- skills do not name the types and projects of this repository;
- files that agents read in full are in English and not too long.

Prints every problem and exits with code 1 if there is at least one.

.EXAMPLE
pwsh scripts/Test-AgentFiles.ps1
#>
[CmdletBinding()]
param(
    # The repository to check. By default, the one that contains this script.
    [string] $Root = (Split-Path $PSScriptRoot -Parent),

    # The maximum length of a file that agents read in full.
    [int] $MaxCharacters = 15000
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$skillsFolder = '.agents/skills'
$architectureFile = 'docs/ARCHITECTURE.md'
$specMapFile = 'docs/SPEC.md'
$specsFolder = 'docs/specs'
$maxDescriptionLength = 1024

$problems = [System.Collections.Generic.List[object]]::new()

function Add-Problem([string] $File, [int] $Line, [string] $Message) {
    $problems.Add([pscustomobject]@{ File = $File; Line = $Line; Message = $Message })
}

# Git knows the exact letter case, which Windows ignores and Linux does not.
function Get-RepositoryFile {
    $files = git -C $Root -c core.quotePath=false ls-files --cached --others --exclude-standard
    if ($LASTEXITCODE -ne 0) {
        throw "Could not list the files of the repository '$Root'."
    }

    $files | Sort-Object -Unique -CaseSensitive | Where-Object { Test-Path -LiteralPath (Join-Path $Root $_) }
}

# Returns the lines with their numbers. Lines of fenced code blocks are marked, because they hold examples.
function Read-MarkdownFile([string] $File) {
    $fence = $null
    $number = 0
    foreach ($text in [System.IO.File]::ReadAllLines((Join-Path $Root $File))) {
        $number++
        $isCode = $null -ne $fence
        if ($text -match '^\s*(`{3,}|~{3,})(.*)$') {
            $marker = $Matches[1]
            if ($null -eq $fence) {
                $fence = $marker
                $isCode = $true
            }
            elseif ($marker.StartsWith($fence) -and [string]::IsNullOrWhiteSpace($Matches[2])) {
                $fence = $null
            }
        }

        [pscustomobject]@{ Number = $number; Text = $text; IsCode = $isCode }
    }
}

# Resolves '.' and '..'. Returns $null if the path leaves the repository.
function Resolve-RepositoryPath([string] $Folder, [string] $Path) {
    $parts = [System.Collections.Generic.List[string]]::new()
    foreach ($part in "$Folder/$Path".Split('/', [System.StringSplitOptions]::RemoveEmptyEntries)) {
        if ($part -eq '.') {
            continue
        }
        if ($part -ne '..') {
            $parts.Add($part)
            continue
        }
        if ($parts.Count -eq 0) {
            return $null
        }
        $parts.RemoveAt($parts.Count - 1)
    }

    $parts -join '/'
}

function Get-ParentFolder([string] $File) {
    $index = $File.LastIndexOf('/')
    $index -lt 0 ? '' : $File.Substring(0, $index)
}

# Builds the anchors that GitHub gives to headings.
function Get-HeadingAnchor([object[]] $Lines) {
    $seen = @{}
    foreach ($line in $Lines) {
        if ($line.IsCode -or $line.Text -notmatch '^#{1,6}\s+(.+?)\s*#*$') {
            continue
        }

        $title = $Matches[1] -replace '\[([^\]]*)\]\([^)]*\)', '$1'
        $anchor = $title.ToLowerInvariant() -replace '[^\p{L}\p{N}\p{M}_\- ]', '' -replace ' ', '-'
        if ($seen.ContainsKey($anchor)) {
            $seen[$anchor]++
            "$anchor-$($seen[$anchor])"
            continue
        }

        $seen[$anchor] = 0
        $anchor
    }
}

function Test-Link([string] $File) {
    foreach ($line in $content[$File] | Where-Object { -not $_.IsCode }) {
        $text = $line.Text -replace '`[^`]*`', ''
        foreach ($match in [regex]::Matches($text, '\]\(\s*<?([^)\s>]+)>?[^)]*\)')) {
            $link = $match.Groups[1].Value
            if ($link -match '^([a-z][a-z0-9+.-]*:|//)') {
                continue
            }

            $path, $anchor = $link.Split('#', 2)
            $target = $path ? (Resolve-RepositoryPath (Get-ParentFolder $File) ([uri]::UnescapeDataString($path))) : $File
            if ($null -eq $target -or -not $knownPaths.Contains($target)) {
                Add-Problem $File $line.Number "The link '$link' leads to a missing file. Check the path and the letter case."
                continue
            }

            [void] $linkedFiles.Add("$File|$target")
            if ($anchor -and $target.EndsWith('.md') -and $anchor -cnotin @(Get-HeadingAnchor (Read-MarkdownFile $target))) {
                Add-Problem $File $line.Number "The link '$link' leads to a missing heading."
            }
        }
    }
}

# An agent silently skips a document that it cannot find, so a wrong name turns the rules off unnoticed.
function Test-MentionedDocument([string] $File) {
    $checked = [System.Collections.Generic.HashSet[string]]::new()
    foreach ($line in $content[$File] | Where-Object { -not $_.IsCode }) {
        foreach ($match in [regex]::Matches($line.Text, '`([\w./-]+\.md)`')) {
            $mention = $match.Groups[1].Value
            if (-not $checked.Add($mention)) {
                continue
            }

            $candidates = @((Resolve-RepositoryPath '' $mention), (Resolve-RepositoryPath (Get-ParentFolder $File) $mention))
            if (-not ($candidates | Where-Object { $_ -and $knownPaths.Contains($_) })) {
                Add-Problem $File $line.Number "The text mentions '$mention', but there is no such file."
            }
        }
    }
}

function Test-SkillHeader([string] $Skill) {
    $file = "$skillsFolder/$Skill/SKILL.md"
    if (-not $content.ContainsKey($file)) {
        Add-Problem "$skillsFolder/$Skill" 0 'The skill has no SKILL.md.'
        return
    }

    $lines = @($content[$file])
    $end = 0
    if ($lines.Count -gt 0 -and $lines[0].Text -ceq '---') {
        $end = ($lines | Select-Object -Skip 1 | Where-Object Text -CEQ '---' | Select-Object -First 1)?.Number ?? 0
    }
    if ($end -eq 0) {
        Add-Problem $file 1 "The file must start with a header between two '---' lines."
        return
    }

    $header = @{}
    foreach ($line in $lines[1..($end - 2)]) {
        if ($line.Text -match '^([\w-]+):\s*(.*)$') {
            $header[$Matches[1]] = [pscustomobject]@{ Value = $Matches[2].Trim(); Line = $line.Number }
        }
    }

    if (-not $header.ContainsKey('name') -or $header['name'].Value -cne $Skill) {
        Add-Problem $file ($header['name']?.Line ?? 1) "The name in the header must match the folder: '$Skill'."
    }
    if ($Skill -cnotmatch '^[a-z0-9]+(-[a-z0-9]+)*$' -or $Skill.Length -gt 64) {
        Add-Problem $file 1 'The skill name must have at most 64 lowercase letters, digits and single hyphens.'
    }

    $description = $header['description']
    if (-not $description -or -not $description.Value) {
        Add-Problem $file (${description}?.Line ?? 1) 'The header has no description on the same line.'
    }
    elseif ($description.Value.Length -gt $maxDescriptionLength) {
        Add-Problem $file $description.Line "The description has $($description.Value.Length) characters, the limit is $maxDescriptionLength."
    }
    elseif ($description.Value -notmatch '^["'']' -and $description.Value -match ':\s|\s#') {
        Add-Problem $file $description.Line "The description contains ': ' or ' #', which breaks YAML. Rephrase it or put it in quotes."
    }
}

function Test-SkillConnection([string] $Skill) {
    $prefix = "$skillsFolder/$Skill/"
    if ($Skill.StartsWith('pr-review-') -and $content.ContainsKey("${prefix}SKILL.md") -and
        -not ($linkedFiles | Where-Object { $_.StartsWith("$skillsFolder/pr-review/") -and $_.EndsWith("|${prefix}SKILL.md") })) {
        Add-Problem "${prefix}SKILL.md" 1 'The pr-review skill does not link to this skill, so it never runs.'
    }

    foreach ($file in $repositoryFiles | Where-Object { $_.StartsWith($prefix) -and $_ -cne "${prefix}SKILL.md" }) {
        if (-not ($linkedFiles | Where-Object { $_.StartsWith($prefix) -and $_.EndsWith("|$file") -and $_ -cne "$file|$file" })) {
            Add-Problem $file 1 'No file of the skill links to this file, so agents will not read it.'
        }
    }
}

function Test-SpecLocation {
    foreach ($file in $repositoryFiles | Where-Object { $_.StartsWith("$specsFolder/") }) {
        if ($file -cnotmatch "^$([regex]::Escape($specsFolder))/[a-z0-9]+(-[a-z0-9]+)*/[a-z0-9]+(-[a-z0-9]+)*\.md$") {
            Add-Problem $file 1 "A spec must be at '$specsFolder/<feature>/<document>.md', named with lowercase letters, digits and single hyphens."
        }
    }

    $features = $specFiles | Where-Object { $_ -cmatch "^$([regex]::Escape($specsFolder))/[^/]+/" } | ForEach-Object { $_.Split('/')[2] } | Sort-Object -Unique
    foreach ($feature in $features) {
        if (-not $content.ContainsKey("$specsFolder/$feature/spec.md")) {
            Add-Problem "$specsFolder/$feature" 1 'The feature folder has no spec.md.'
        }
    }
}

# Agents find a spec only through the map, so they do not read a spec that is missing there.
function Test-SpecMap {
    if (-not $content.ContainsKey($specMapFile)) {
        Add-Problem $specMapFile 1 'The map of the specs does not exist.'
        return
    }

    foreach ($file in $specFiles | Where-Object { -not $linkedFiles.Contains("$specMapFile|$_") }) {
        Add-Problem $file 1 "The map $specMapFile does not link to this spec, so agents will not find it."
    }
}

function Test-ArchitectureRule {
    $defined = [System.Collections.Generic.HashSet[string]]::new()
    if ($content.ContainsKey($architectureFile)) {
        foreach ($line in $content[$architectureFile]) {
            if (-not $line.IsCode -and $line.Text -match '^#+\s+(ARCH-\d+)\b' -and -not $defined.Add($Matches[1])) {
                Add-Problem $architectureFile $line.Number "The rule $($Matches[1]) is defined twice."
            }
        }
    }

    foreach ($file in $content.Keys) {
        foreach ($line in $content[$file]) {
            foreach ($match in [regex]::Matches($line.Text, '\bARCH-\d+\b')) {
                if (-not $defined.Contains($match.Value)) {
                    Add-Problem $file $line.Number "The rule $($match.Value) is not defined in $architectureFile."
                }
            }
        }
    }
}

# Project facts belong in the documents. In a skill they become outdated and make it unusable elsewhere.
function Test-ProjectName([string[]] $SkillFiles) {
    $names = [System.Collections.Generic.HashSet[string]]::new()
    foreach ($file in $repositoryFiles) {
        if ($file.EndsWith('.csproj')) {
            $project = [System.IO.Path]::GetFileNameWithoutExtension($file)
            [void] $names.Add($project)
            $shortName = $project.Split('.')[-1]
            # A single word such as Tools or Tests is too common to be a project name.
            if ($shortName -cmatch '[a-z][A-Z]') {
                [void] $names.Add($shortName)
            }
        }
        elseif ($file.EndsWith('.cs')) {
            $code = [System.IO.File]::ReadAllText((Join-Path $Root $file))
            foreach ($match in [regex]::Matches($code, '(?m)^[ \t]*(?:[a-z]+ )*(?:class|interface|enum|struct|record(?: class| struct)?) (\w+)')) {
                [void] $names.Add($match.Groups[1].Value)
            }
        }
    }

    foreach ($file in $SkillFiles) {
        foreach ($line in $content[$file]) {
            foreach ($match in [regex]::Matches($line.Text, '`([\w.]+)`')) {
                if ($names.Contains($match.Groups[1].Value)) {
                    Add-Problem $file $line.Number "The skill names '$($match.Groups[1].Value)' from this repository. Move the fact to the documents or use a made-up name."
                }
            }
        }
    }
}

function Test-LanguageAndLength([string] $File) {
    $foreign = $content[$File] | Where-Object { $_.Text -match '\p{IsCyrillic}' } | Select-Object -First 1
    if ($foreign) {
        Add-Problem $File $foreign.Number 'The file must be in English, but it contains Cyrillic letters.'
    }

    $length = [System.IO.File]::ReadAllText((Join-Path $Root $File)).ReplaceLineEndings("`n").Length
    if ($length -gt $MaxCharacters) {
        Add-Problem $File 1 "The file has $length characters, the limit is $MaxCharacters. Shorten it or move details to a file that is read only when needed."
    }
}

$repositoryFiles = @(Get-RepositoryFile)

$knownPaths = [System.Collections.Generic.HashSet[string]]::new()
foreach ($file in $repositoryFiles) {
    for ($path = $file; $path; $path = Get-ParentFolder $path) {
        [void] $knownPaths.Add($path)
    }
}

$content = [System.Collections.Generic.SortedDictionary[string, object[]]]::new([System.StringComparer]::Ordinal)
foreach ($file in $repositoryFiles | Where-Object { $_ -cmatch '^(AGENTS\.md|docs/.+\.md|\.agents/.+\.md)$' }) {
    $content[$file] = @(Read-MarkdownFile $file)
}
if ($content.Count -eq 0) {
    throw "No files for AI agents were found in '$Root'."
}

$skillFiles = @($content.Keys | Where-Object { $_.StartsWith("$skillsFolder/") })
$skills = @($repositoryFiles | Where-Object { $_ -cmatch "^$([regex]::Escape($skillsFolder))/[^/]+/" } |
    ForEach-Object { $_.Split('/')[2] } | Sort-Object -Unique)

$specFiles = @($content.Keys | Where-Object { $_.StartsWith("$specsFolder/") })

# Filled by Test-Link with "source|target" pairs.
$linkedFiles = [System.Collections.Generic.HashSet[string]]::new()

foreach ($file in $content.Keys) {
    Test-Link $file
    Test-MentionedDocument $file
}
foreach ($skill in $skills) {
    Test-SkillHeader $skill
    Test-SkillConnection $skill
}
Test-SpecLocation
Test-SpecMap
Test-ArchitectureRule
Test-ProjectName $skillFiles

# Agents read the specs in full too. Other documents may be longer and contain examples in other languages.
foreach ($file in $content.Keys | Where-Object { $_ -cin @('AGENTS.md', $architectureFile, $specMapFile) -or $_ -cin $specFiles -or $_.StartsWith('.agents/') }) {
    Test-LanguageAndLength $file
}

foreach ($problem in $problems | Sort-Object File, Line) {
    $line = [Math]::Max($problem.Line, 1)
    if ($env:GITHUB_ACTIONS -eq 'true') {
        $message = $problem.Message.Replace('%', '%25')
        Write-Output "::error file=$($problem.File),line=$line::$message"
    }
    else {
        Write-Output "$($problem.File):${line}: $($problem.Message)"
    }
}

Write-Output "Checked $($content.Count) files, $($skills.Count) skills and $($specFiles.Count) specs, found $($problems.Count) problems."
exit ($problems.Count -gt 0 ? 1 : 0)
