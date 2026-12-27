<#
Builds the two plugin files and packs them for the N.I.N.A. plugin catalog.
  QualitySessionMeter 1.x (.NET Framework) for N.I.N.A. 2
  QualitySessionMeter 2.x (.NET) for N.I.N.A. 3
One GitHub release, tagged with the 2.x version, carries both archives and both manifests.
#>
param(
    [string]$OutputFolder = 'artifacts/package',
    [string]$Tag = '',
    [string]$ManifestTool = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$output = [IO.Path]::GetFullPath((Join-Path $root $OutputFolder))
if (Test-Path $output) { throw "$output already exists." }
New-Item -ItemType Directory -Force $output | Out-Null

if (-not $ManifestTool) {
    $ManifestTool = Join-Path $output 'CreateManifest.ps1'
    Invoke-WebRequest 'https://raw.githubusercontent.com/isbeorn/nina.plugin.manifests/main/tools/CreateManifest.ps1' -OutFile $ManifestTool
}
$ManifestTool = (Resolve-Path $ManifestTool).Path

function Get-Property([string]$Framework, [string]$Name) { (dotnet msbuild QualitySessionMeter.csproj "-p:TargetFramework=$Framework" "-getProperty:$Name").Trim() }

$release = Get-Property 'net8.0-windows7.0' 'Version'
if ($Tag -and $Tag -ne $release) { throw "Tag $Tag does not match version $release." }

dotnet build QualitySessionMeter.csproj -c Release -nologo
if ($LASTEXITCODE -ne 0) { throw 'The plugin does not build.' }

foreach ($framework in 'net48', 'net8.0-windows7.0') {
    $version = Get-Property $framework 'Version'
    $minimum = Get-Property $framework 'NinaPackageVersion'
    $folder = Join-Path $output "files-$version"
    New-Item -ItemType Directory $folder | Out-Null
    Copy-Item "bin/Release/$framework/QualitySessionMeter.dll", 'README.md', 'CHANGELOG.md', 'LICENSE', 'SECURITY.md' $folder
    $file = Join-Path $folder 'QualitySessionMeter.dll'
    & "$PSScriptRoot/VerifyProductionAssembly.ps1" -File $file -ExpectedVersion $version

    $archive = "QualitySessionMeter.$version.zip"
    Push-Location $output
    try {
        & $ManifestTool -file $file -installerUrl "https://github.com/astropuzzo/QualitySessionMeter/releases/download/$release/$archive" -createArchive -includeAll | Out-Null
        Move-Item 'QualitySessionMeter.zip' $archive
        Move-Item 'manifest.json' "QualitySessionMeter.$version.manifest.json"
    } finally { Pop-Location }

    $manifest = Get-Content (Join-Path $output "QualitySessionMeter.$version.manifest.json") -Raw | ConvertFrom-Json
    $written = ($manifest.Version.Major, $manifest.Version.Minor, $manifest.Version.Patch, $manifest.Version.Build) -join '.'
    $m = $manifest.MinimumApplicationVersion
    $needs = ($m.Major, $m.Minor, $m.Patch, $m.Build) -join '.'
    $hash = (Get-FileHash (Join-Path $output $archive) -Algorithm SHA256).Hash
    if ($written -ne $version) { throw "Manifest version $written, expected $version." }
    if ($needs -ne $minimum) { throw "Manifest asks for N.I.N.A. $needs, built against $minimum." }
    if ($manifest.Installer.Checksum -ne $hash) { throw 'Manifest checksum does not match the archive.' }
    # Laid out as in the catalog repository, ready to copy.
    $entry = Join-Path $output "manifests/Q/QualitySessionMeter/$minimum/$version"
    New-Item -ItemType Directory -Force $entry | Out-Null
    Copy-Item (Join-Path $output "QualitySessionMeter.$version.manifest.json") (Join-Path $entry 'manifest.json')
    Write-Output "$archive for N.I.N.A. $minimum and later, SHA256 $hash"
}
