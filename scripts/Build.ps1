param([string] $Dotnet = 'dotnet')

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$commit = & git -C $root rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Could not identify the source commit.' }
$version = & (Join-Path $PSScriptRoot 'Get-Version.ps1')

if (& git -C $root status --porcelain) {
    throw 'Commit the working tree before packaging so the executable and source archive correspond.'
}
if ($LASTEXITCODE -ne 0) { throw 'Could not check the working tree.' }

$baseVersion = $version.Split('-')[0]
$output = Join-Path $root "dist/$baseVersion"
$name = "Sweep-Net-$version"
$publish = Join-Path $root 'src/obj/package/publish'
New-Item -ItemType Directory -Force -Path $output | Out-Null

& $Dotnet publish (Join-Path $root 'src/sweepnet.csproj') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None -p:DebugSymbols=false "-p:SweepNetVersion=$version" -o $publish
if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }

$executable = Join-Path $publish 'sweep-net.exe'
if ([System.Diagnostics.FileVersionInfo]::GetVersionInfo($executable).ProductVersion -ne $version) {
    throw 'The executable version does not match the calculated version.'
}
if ((& git -C $root rev-parse HEAD) -ne $commit -or (& git -C $root status --porcelain)) {
    throw 'The working tree changed during packaging.'
}

$archive = Join-Path $publish "$name-source.zip"
& git -C $root archive --format=zip "--prefix=$name/" "--output=$archive" $commit
if ($LASTEXITCODE -ne 0) { throw 'Source archive creation failed.' }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::Open($archive, [System.IO.Compression.ZipArchiveMode]::Update)
try {
    $entry = $zip.GetEntry("$name/VERSION")
    if ($null -ne $entry) { $entry.Delete() }
    $entry = $zip.CreateEntry("$name/VERSION")
    $writer = New-Object System.IO.StreamWriter($entry.Open())
    try { $writer.WriteLine($version) } finally { $writer.Dispose() }
} finally {
    $zip.Dispose()
}

Copy-Item -LiteralPath $archive -Destination $output -Force
Copy-Item -LiteralPath $executable -Destination (Join-Path $output "$name.exe") -Force
Write-Host "Created $name.exe and $name-source.zip in $output"
