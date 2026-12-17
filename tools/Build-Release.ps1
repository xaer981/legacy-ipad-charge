#Requires -Version 5.1
[CmdletBinding()]
param([string]$Dotnet = 'dotnet', [string]$OutputDirectory = 'bin\release')

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$release = [IO.Path]::GetFullPath([IO.Path]::Combine($root, $OutputDirectory))
$stage = Join-Path $release ('package-' + [guid]::NewGuid().ToString('N'))
$content = Join-Path $stage 'content'
$published = Join-Path $stage 'publish'
$guiPublished = Join-Path $stage 'publish-gui'
$assetName = 'legacy-ipad-charge-windows-x64.zip'
$archive = Join-Path $release $assetName
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Copy-RuntimeNotices([string]$AssetsPath, [string]$PackName, [string]$Prefix, [string]$LicenseName, [switch]$ThirdPartyNotices) {
    $assets = Get-Content -LiteralPath $AssetsPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $runtime = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies |
        Where-Object name -EQ $PackName
    if ($runtime.version -notmatch '^\[([^,\s]+),\s*\1\]$') {
        throw "Could not identify the exact published runtime pack $PackName."
    }
    $runtimeVersion = $Matches[1]
    $runtimePack = $assets.packageFolders.PSObject.Properties.Name | ForEach-Object {
        Join-Path $_ "$PackName\$runtimeVersion"
    } | Where-Object { [IO.Directory]::Exists($_) } | Select-Object -First 1
    if (-not $runtimePack) { throw "Missing runtime pack $PackName and its notices." }
    Copy-Item -LiteralPath (Join-Path $runtimePack $LicenseName) -Destination (Join-Path $content "$Prefix-LICENSE.txt")
    if ($ThirdPartyNotices) {
        Copy-Item -LiteralPath (Join-Path $runtimePack 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $content "$Prefix-THIRD-PARTY-NOTICES.txt")
    }
}

$null = [IO.Directory]::CreateDirectory($content)
Push-Location -LiteralPath $root
try {
    $publishOptions = @(
        'publish', 'src/LegacyIpadCharge', '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true'
        '-p:Platform=AnyCPU', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true'
        '-p:DebugType=None', '-o', $published, '-warnaserror'
    )
    & $Dotnet @publishOptions
    if ($LASTEXITCODE -ne 0) { throw 'Publishing the Windows CLI failed.' }

    Copy-Item -LiteralPath (Join-Path $published 'legacy-ipad-charge.exe') -Destination $content
    Copy-RuntimeNotices 'src/LegacyIpadCharge/obj/project.assets.json' 'microsoft.netcore.app.runtime.win-x64' 'dotnet' 'LICENSE.TXT' -ThirdPartyNotices

    $guiOptions = @(
        'publish', 'src/LegacyIpadCharge.Gui', '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true'
        '-p:Platform=AnyCPU', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true'
        '-p:DebugType=None', '-o', $guiPublished, '-warnaserror'
    )
    & $Dotnet @guiOptions
    if ($LASTEXITCODE -ne 0) { throw 'Publishing the Windows GUI failed.' }

    Copy-Item -LiteralPath (Join-Path $guiPublished 'legacy-ipad-charge-gui.exe') -Destination $content
    Copy-RuntimeNotices 'src/LegacyIpadCharge.Gui/obj/project.assets.json' 'microsoft.windowsdesktop.app.runtime.win-x64' 'dotnet-windowsdesktop' 'LICENSE'

    Copy-Item -LiteralPath 'QUICKSTART.md' -Destination (Join-Path $content 'README.md')
    foreach ($file in @(
        'LICENSE'
        'docs/README.md'
        'docs/libusb-charge.md'
        'docs/linux.md'
        'docs/compatibility.md'
        'docs/diagnostics.md'
        'docs/references.md'
    )) {
        $destination = Join-Path $content $file
        $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
        Copy-Item -LiteralPath $file -Destination $destination
    }

    $temporaryZip = Join-Path $stage $assetName
    [IO.Compression.ZipFile]::CreateFromDirectory($content, $temporaryZip, 'Optimal', $false)
    if ([IO.File]::Exists($archive)) {
        [IO.File]::Replace($temporaryZip, $archive, [System.Management.Automation.Language.NullString]::Value)
    } else {
        [IO.File]::Move($temporaryZip, $archive)
    }
    $hash = Get-FileHash -LiteralPath $archive -Algorithm SHA256
    Set-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt') -Encoding Ascii -Value "$($hash.Hash)  $assetName"
    $hash
} finally {
    Pop-Location
    $resolvedStage = (Resolve-Path -LiteralPath $stage).ProviderPath
    $resolvedRelease = (Resolve-Path -LiteralPath $release).ProviderPath
    if ([IO.Directory]::GetParent($resolvedStage).FullName -eq $resolvedRelease -and
        [IO.Path]::GetFileName($resolvedStage) -match '^package-[0-9a-f]{32}$') {
        Microsoft.PowerShell.Management\Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
}
