$ErrorActionPreference = 'Stop'
$script = Join-Path (Split-Path $PSScriptRoot -Parent) 'scripts/Get-Version.ps1'
$testRoot = Join-Path $PSScriptRoot 'obj'
$fixture = Join-Path $testRoot ('version-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixture -Force | Out-Null

function Invoke-FixtureGit([string[]] $Arguments) {
    & git.exe -C $fixture @Arguments | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Git fixture failed: $($Arguments -join ' ')" }
}

function Require-Version([string] $Expected) {
    $actual = & $script -RepositoryRoot $fixture
    if ($actual -ne $Expected) { throw "Expected $Expected, got $actual" }
}

try {
    Invoke-FixtureGit @('init', '-q', '-b', 'main')
    Invoke-FixtureGit @('config', 'user.name', 'Version test')
    Invoke-FixtureGit @('config', 'user.email', 'version-test@example.invalid')
    Invoke-FixtureGit @('config', 'commit.gpgsign', 'false')
    Invoke-FixtureGit @('config', 'tag.gpgsign', 'false')
    Invoke-FixtureGit @('commit', '-q', '--allow-empty', '-m', 'Initial release')
    Invoke-FixtureGit @('tag', 'v3.2')
    Require-Version '3.2.0'
    Invoke-FixtureGit @('commit', '-q', '--allow-empty', '-m', 'fix: first correction')
    Require-Version '3.2.1-1'
    Invoke-FixtureGit @('commit', '-q', '--allow-empty', '-m', 'fix: second correction')
    Require-Version '3.2.1-2'
    Invoke-FixtureGit @('tag', 'v3.2.1')
    Require-Version '3.2.1'
    Invoke-FixtureGit @('commit', '-q', '--allow-empty', '-m', 'fix: another correction')
    Require-Version '3.2.2-1'
    Invoke-FixtureGit @('commit', '-q', '--allow-empty', '-m', 'feat: add a filter')
    Require-Version '3.3.0-1'
    Invoke-FixtureGit @('commit', '-q', '--allow-empty', '-m', 'fix: refine the filter')
    Require-Version '3.3.0-2'
    Invoke-FixtureGit @('commit', '-q', '--allow-empty', '-m', 'refactor(api)!: change the contract')
    Require-Version '4.0.0-1'
    Invoke-FixtureGit @('commit', '-q', '--allow-empty', '-m', 'docs: document the new contract')
    Require-Version '4.0.0-2'
    Invoke-FixtureGit @('tag', 'v4.0.0')
    Require-Version '4.0.0'
    Invoke-FixtureGit @('commit', '-q', '--allow-empty', '-m', 'feat: update protocol', '-m', 'BREAKING CHANGE: old protocol removed')
    Require-Version '5.0.0-1'

    $archive = Join-Path $fixture 'archive'
    New-Item -ItemType Directory -Path $archive | Out-Null
    Set-Content -LiteralPath (Join-Path $archive 'VERSION') -Value '3.2.1-2'
    if ((& $script -RepositoryRoot $archive) -ne '3.2.1-2') { throw 'Archived build lost its version.' }
    Set-Content -LiteralPath (Join-Path $archive 'VERSION') -Value 'tag: v3.2.1'
    if ((& $script -RepositoryRoot $archive) -ne '3.2.1') { throw 'Tagged archive lost its version.' }

    Write-Host 'Version tests passed: legacy tags, builds, patch/minor/major transitions, stable tags and archive stamps.'
} finally {
    $resolved = (Resolve-Path -LiteralPath $fixture).Path
    $parent = (Resolve-Path -LiteralPath $testRoot).Path.TrimEnd('\') + '\'
    if ($resolved.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
