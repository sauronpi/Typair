#Requires -Version 5.1
[CmdletBinding()]
param(
    [ValidateSet('framework-dependent', 'self-contained', 'all')]
    [string]$Mode = 'all'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'Typair.Desktop/Typair.Desktop.csproj'
$artifacts = Join-Path $root 'artifacts'
$outputRoot = Join-Path $artifacts 'win-x64'
[xml]$props = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw
$version = $props.SelectSingleNode('/Project/PropertyGroup/Version').InnerText.Trim()
if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+$') {
    throw 'Expected a numeric major.minor.patch Version in Directory.Build.props.'
}

foreach ($target in 'framework-dependent', 'self-contained') {
    if ($Mode -ne 'all' -and $Mode -ne $target) {
        continue
    }

    $name = "Typair-Desktop-$version-win-x64-$target"
    $directory = [IO.Path]::GetFullPath((Join-Path $outputRoot $name))
    if ([IO.Path]::GetDirectoryName($directory) -ne $outputRoot) {
        throw "Invalid publish directory: $directory"
    }
    # A junction can redirect a valid-looking path outside the release tree.
    foreach ($path in $artifacts, $outputRoot, $directory) {
        if (Test-Path -LiteralPath $path) {
            $item = Get-Item -LiteralPath $path -Force
            if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "Expected a regular directory: $path"
            }
        }
    }
    if ([IO.Directory]::Exists($directory)) {
        [IO.Directory]::Delete($directory, $true)
    }

    $publishArgs = @('publish', $project, '-c', 'Release', '-r', 'win-x64', '-o', $directory)
    if ($target -eq 'self-contained') {
        $publishArgs += @('--self-contained', 'true', '-p:PublishSingleFile=true')
    } else {
        $publishArgs += @('--self-contained', 'false')
    }

    Write-Host "Publishing artifacts/win-x64/$name/"
    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed for $target (exit code $LASTEXITCODE)"
    }
}
