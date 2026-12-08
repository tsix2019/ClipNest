<#
.SYNOPSIS
  Lays out a published ClipNest build as an MSIX package and packs it (unsigned: the Microsoft Store signs it).

.EXAMPLE
  dotnet publish src/ClipNest.App/ClipNest.App.csproj -c Release -r win-x64 -p:Platform=x64 `
    -p:WindowsAppSDKSelfContained=true -p:SelfContained=true -p:PublishAot=true -o publish/win-x64
  ./packaging/make-msix.ps1 -PublishDir publish/win-x64 -Arch x64 -OutDir dist/store

  Produces dist/store/ClipNest-<version>-<arch>.msix. Bundle several with:
  makeappx bundle /d dist/store /p dist/ClipNest-<version>.msixbundle /bv <version>.0 /o
#>
param(
  [Parameter(Mandatory)] [string] $PublishDir,
  [Parameter(Mandatory)] [ValidateSet('x64', 'arm64')] [string] $Arch,
  [string] $OutDir = 'dist/store',
  [string] $Version,                 # x.y.z; default: <Version> in Directory.Build.props
  [string] $IdentityName,            # Partner Center Package/Identity/Name; default: the manifest placeholder
  [string] $Publisher,               # Partner Center Package/Identity/Publisher (CN=...)
  [string] $PublisherDisplayName,    # Partner Center Package/Properties/PublisherDisplayName
  [string] $SdkBin                   # folder with makeappx.exe/makepri.exe; default: newest Windows 10/11 SDK
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (-not $Version) { $Version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version | Select-Object -First 1 }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version must be x.y.z, got '$Version'" }
$packageVersion = "$Version.0" # the fourth part is reserved for the Store and must be 0

if (-not $SdkBin) {
  $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
  $SdkBin = Get-ChildItem $kits -Directory -Filter '10.*' | Sort-Object { [version]$_.Name } -Descending |
    ForEach-Object { Join-Path $_.FullName 'x64' } | Where-Object { Test-Path (Join-Path $_ 'makeappx.exe') } | Select-Object -First 1
  if (-not $SdkBin) { throw "makeappx.exe not found under $kits; install the Windows SDK or pass -SdkBin" }
}
$makeappx = Join-Path $SdkBin 'makeappx.exe'
$makepri = Join-Path $SdkBin 'makepri.exe'

# 1. Layout: the published app + the Store visual assets + AppxManifest.xml.
$layout = Join-Path ([IO.Path]::GetTempPath()) "clipnest-msix-$Arch-$PID"
if (Test-Path $layout) { Remove-Item -Recurse -Force $layout }
Copy-Item -Recurse (Resolve-Path $PublishDir).Path $layout
Get-ChildItem $layout -Recurse -Include *.pdb | Remove-Item
New-Item -ItemType Directory -Force (Join-Path $layout 'Assets\Store') | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'Assets\*.png') (Join-Path $layout 'Assets\Store')

$manifest = [xml](Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot 'Package.appxmanifest'))
$manifest.Package.Identity.Version = $packageVersion
$manifest.Package.Identity.ProcessorArchitecture = $Arch
if ($IdentityName) { $manifest.Package.Identity.Name = $IdentityName }
if ($Publisher) { $manifest.Package.Identity.Publisher = $Publisher }
if ($PublisherDisplayName) { $manifest.Package.Properties.PublisherDisplayName = $PublisherDisplayName }
if ($manifest.Package.Identity.Name -like '*PLACEHOLDER*') { Write-Warning 'Package identity is still the placeholder: fill it from Partner Center before uploading (see packaging/Package.appxmanifest).' }
$manifestPath = Join-Path $layout 'AppxManifest.xml'
$manifest.Save($manifestPath)

# 2. resources.pri: the Store images (scale/targetsize/altform variants, so the shell picks the right one) merged
#    with the PRI files of the build (ClipNest.pri with the compiled XAML, and the self-contained WinUI/Windows App
#    SDK ones). In a package, MRT Core loads resources.pri from the package root.
#    Two passes: a folder indexer names resources relative to its startIndexAt, so indexing "Assets\Store" directly
#    yields "Files/StoreLogo.png" and Partner Center cannot find "Assets\Store\StoreLogo.png" from the manifest; and
#    indexing the whole layout from the root collides with the WinUI PRI entries. So the images are indexed from the
#    root of a scratch folder that holds only Assets\Store (store.pri), and that PRI is merged like the others.
$pris = Get-ChildItem $layout -Filter '*.pri' | Where-Object Name -ne 'resources.pri'
$scratch = Join-Path ([IO.Path]::GetTempPath()) "clipnest-pri-$Arch-$PID"
if (Test-Path $scratch) { Remove-Item -Recurse -Force $scratch }
New-Item -ItemType Directory -Force (Join-Path $scratch 'Assets\Store') | Out-Null
Copy-Item (Join-Path $layout 'Assets\Store\*.png') (Join-Path $scratch 'Assets\Store')
$storeConfig = Join-Path $scratch 'store-priconfig.xml'
$storePri = Join-Path $layout 'store.pri'
@"
<?xml version="1.0" encoding="utf-8"?>
<resources targetOsVersion="10.0.0" majorVersion="1">
  <index root="\" startIndexAt="\">
    <default>
      <qualifier name="Language" value="en-US" />
      <qualifier name="Contrast" value="standard" />
      <qualifier name="Scale" value="100" />
      <qualifier name="HomeRegion" value="001" />
      <qualifier name="TargetSize" value="256" />
      <qualifier name="LayoutDirection" value="LTR" />
      <qualifier name="Theme" value="dark" />
      <qualifier name="AlternateForm" value="" />
      <qualifier name="DXFeatureLevel" value="DX9" />
      <qualifier name="Configuration" value="" />
      <qualifier name="DeviceFamily" value="Universal" />
      <qualifier name="Custom" value="" />
    </default>
    <indexer-config type="folder" foldernameAsQualifier="true" filenameAsQualifier="true" qualifierDelimiter="." />
  </index>
</resources>
"@ | Set-Content -Encoding UTF8 $storeConfig
& $makepri new /pr $scratch /cf $storeConfig /mn $manifestPath /of $storePri /o | Out-Host
if ($LASTEXITCODE -ne 0) { throw "makepri (store images) failed ($LASTEXITCODE)" }

$config = Join-Path $scratch 'priconfig.xml'
$priIndex = (@($pris) + (Get-Item $storePri) | ForEach-Object { "<index root=""\"" startIndexAt=""$($_.Name)""><indexer-config type=""PRI"" /></index>" }) -join "`n  "
@"
<?xml version="1.0" encoding="utf-8"?>
<resources targetOsVersion="10.0.0" majorVersion="1">
  $priIndex
</resources>
"@ | Set-Content -Encoding UTF8 $config
& $makepri new /pr $layout /cf $config /mn $manifestPath /of (Join-Path $layout 'resources.pri') /o | Out-Host
if ($LASTEXITCODE -ne 0) { throw "makepri failed ($LASTEXITCODE)" }
Remove-Item $storePri
Remove-Item -Recurse -Force $scratch

# Fail the build rather than upload a package Partner Center rejects ("cannot find image Assets\Store\...").
$dump = Join-Path ([IO.Path]::GetTempPath()) "clipnest-pri-dump-$Arch-$PID.xml"
& $makepri dump /if (Join-Path $layout 'resources.pri') /of $dump /o | Out-Null
$named = Select-String -Path $dump -Pattern 'uri="ms-resource://[^"]*/Files/([^"]+)"' -AllMatches | ForEach-Object { $_.Matches } | ForEach-Object { $_.Groups[1].Value }
Remove-Item $dump
foreach ($img in 'StoreLogo', 'Square44x44Logo', 'Square150x150Logo', 'Wide310x150Logo', 'SmallTile', 'LargeTile') {
  if ("Assets/Store/$img.png" -notin $named) { throw "resources.pri has no Files/Assets/Store/$img.png" }
}

# 3. Pack (unsigned).
New-Item -ItemType Directory -Force $OutDir | Out-Null
$msix = Join-Path (Resolve-Path $OutDir).Path "ClipNest-$Version-$Arch.msix"
& $makeappx pack /d $layout /p $msix /o | Out-Host
if ($LASTEXITCODE -ne 0) { throw "makeappx pack failed ($LASTEXITCODE)" }
Remove-Item -Recurse -Force $layout
"{0}: {1:N1} MB" -f (Split-Path -Leaf $msix), ((Get-Item $msix).Length / 1MB)
