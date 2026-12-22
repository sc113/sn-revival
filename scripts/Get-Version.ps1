param([string] $RepositoryRoot = (Split-Path $PSScriptRoot -Parent))

$ErrorActionPreference = 'Stop'

function Read-Git([string[]] $Arguments) {
    $result = & git -C $RepositoryRoot @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Git command failed: $($Arguments -join ' ')"
    }
    return $result
}

function Convert-ReleaseTag([string] $Tag) {
    if ($Tag -match '^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:\.(0|[1-9][0-9]*))?$') {
        return [version]::new([int] $Matches[1], [int] $Matches[2], [int] $Matches[3])
    }
}

if (-not (Test-Path (Join-Path $RepositoryRoot '.git'))) {
    $stamp = (Get-Content -LiteralPath (Join-Path $RepositoryRoot 'VERSION') -Raw).Trim()
    if ($stamp -match '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-(0|[1-9][0-9]*))?$') {
        return $stamp
    }
    $tags = [regex]::Matches($stamp, 'tag: (v[0-9]+\.[0-9]+(?:\.[0-9]+)?)(?=,|$)')
    $released = $tags | ForEach-Object { Convert-ReleaseTag $_.Groups[1].Value } | Sort-Object -Descending | Select-Object -First 1
    if ($null -ne $released) { return $released.ToString(3) }
    return '0.0.0-0'
}

$releases = foreach ($tag in (Read-Git @('tag', '--merged', 'HEAD', '--list', 'v*'))) {
    $number = Convert-ReleaseTag $tag
    if ($null -ne $number) {
        [pscustomobject]@{ Tag = $tag; Version = $number }
    }
}
$release = $releases | Sort-Object Version -Descending | Select-Object -First 1
if ($null -eq $release) {
    throw 'No reachable release tag. Fetch the Git history and tags before building.'
}

$head = Read-Git @('rev-parse', 'HEAD')
$releaseCommit = Read-Git @('rev-list', '-n', '1', $release.Tag)
if ($head -eq $releaseCommit) {
    return $release.Version.ToString(3)
}
if ((Read-Git @('rev-parse', '--is-shallow-repository')) -eq 'true') {
    throw 'A complete Git history is required to calculate the build version.'
}

# The already distributed 3.2 builds predate the automatic numbering.
$start = $releaseCommit
$legacyBuild = '6d23d2dd19200295e11d25dd31f5f356c968efea'
if ($release.Tag -eq 'v3.2' -and (Read-Git @('rev-list', "$releaseCommit..HEAD")) -contains $legacyBuild) {
    $start = $legacyBuild
}

$messages = (Read-Git @('log', '--reverse', '--format=%B%x1e', "$start..HEAD")) -join "`n"
$level = 1
$build = 0
foreach ($message in $messages.Split([char] 30)) {
    $message = $message.Trim()
    if (-not $message) { continue }
    $change = 1
    if ($message -match '^[a-z]+(?:\([^\r\n)]+\))?!:' -or $message -match '(?m)^BREAKING[ -]CHANGE:') {
        $change = 3
    } elseif ($message -match '^feat(?:\([^\r\n)]+\))?:') {
        $change = 2
    }
    if ($change -gt $level) {
        $level = $change
        $build = 0
    }
    $build++
}

$version = $release.Version
$major = $version.Major
$minor = $version.Minor
$patch = $version.Build
switch ($level) {
    3 { $major++; $minor = 0; $patch = 0 }
    2 { $minor++; $patch = 0 }
    1 { $patch++ }
}

return "$major.$minor.$patch-$([Math]::Max(1, $build))"
