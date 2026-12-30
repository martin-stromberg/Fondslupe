#requires -Version 5.1
<#
.SYNOPSIS
    Publishes Fondslupe for win-x64 and linux-x64 (self-contained), embeds
    release-metadata.json into each package and creates the versioned ZIP assets.

.DESCRIPTION
    Single implementation of the packaging step, used by every CI context
    (pr-package-smoke, branch-package-release, release) so development artifacts and
    release assets are produced identically. Fails hard when any mandatory artifact
    or metadata field is missing.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [Parameter(Mandatory = $false)]
    [string]$UpdateChannel = "prerelease",

    [Parameter(Mandatory = $false)]
    [string]$OutputDirectory = "artifacts"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($Version)) {
    throw "Version must be set."
}

if (Test-Path -LiteralPath "publish") {
    Remove-Item -Recurse -Force "publish"
}
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

$commitSha = $env:GITHUB_SHA
if ([string]::IsNullOrWhiteSpace($commitSha)) {
    $commitSha = (git rev-parse HEAD).Trim()
}

$assetPaths = New-Object System.Collections.Generic.List[string]

foreach ($runtime in @("win-x64", "linux-x64")) {
    $output = Join-Path "publish" $runtime
    dotnet publish src/Fondslupe.Web/Fondslupe.Web.csproj --configuration Release --framework net10.0 --runtime $runtime --self-contained true --output $output -p:Version=$Version
    if ($LASTEXITCODE -ne 0) {
        throw "Publish failed for $runtime."
    }

    # Ship the installation/update scripts inside the package: identical logic for
    # development artifacts and release assets (project contract).
    $scriptsTarget = Join-Path $output "install"
    New-Item -ItemType Directory -Path $scriptsTarget -Force | Out-Null
    Copy-Item -LiteralPath "scripts/install/Install-Fondslupe.ps1" -Destination $scriptsTarget
    Copy-Item -LiteralPath "scripts/install/install-fondslupe.sh" -Destination $scriptsTarget

    $metadata = [ordered]@{
        schemaVersion      = "1"
        productName        = "Fondslupe"
        version            = $Version
        commitSha          = $commitSha
        buildUtc           = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ")
        runtimeIdentifier  = $runtime
        packageFormat      = "zip"
        updateChannel      = $UpdateChannel
    } | ConvertTo-Json
    Set-Content -LiteralPath (Join-Path $output "release-metadata.json") -Value $metadata -Encoding UTF8

    $publishPath = (Resolve-Path $output).Path
    if ((Get-ChildItem -LiteralPath $publishPath -File -Recurse -Force).Count -eq 0) {
        throw "The publish directory for $runtime is empty."
    }

    $archivePath = Join-Path $OutputDirectory "Fondslupe-v$Version-$runtime.zip"
    if (Test-Path -LiteralPath $archivePath) {
        Remove-Item -Force -LiteralPath $archivePath
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $publishPath,
        (Join-Path $PWD $archivePath),
        [System.IO.Compression.CompressionLevel]::Optimal,
        $false
    )

    $archive = [System.IO.Compression.ZipFile]::OpenRead((Join-Path $PWD $archivePath))
    try {
        if ($archive.Entries.Count -eq 0) {
            throw "The release archive for $runtime is empty."
        }
        $names = $archive.Entries | ForEach-Object { $_.FullName }
        foreach ($required in @("release-metadata.json", "install/Install-Fondslupe.ps1", "install/install-fondslupe.sh")) {
            if ($names -notcontains $required) {
                throw "The release archive for $runtime lacks mandatory entry '$required'."
            }
        }
    }
    finally {
        $archive.Dispose()
    }

    $assetPaths.Add((Join-Path $PWD $archivePath))
}

# Validate the embedded metadata of both packages with the same validator the release uses.
foreach ($runtime in @("win-x64", "linux-x64")) {
    $metadataFile = Join-Path "publish" (Join-Path $runtime "release-metadata.json")
    node scripts/validate-release-metadata.mjs $metadataFile
    if ($LASTEXITCODE -ne 0) {
        throw "release-metadata.json validation failed for $runtime."
    }
}

Write-Host "Packages created:"
foreach ($asset in $assetPaths) {
    Write-Host "  $asset"
}

if ($env:GITHUB_OUTPUT) {
    "asset_paths=$($assetPaths -join ';')" | Add-Content -Path $env:GITHUB_OUTPUT
}
