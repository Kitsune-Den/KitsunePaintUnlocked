# Pack release zips for KitsunePaintUnlocked.
#
# Reads from ./PaintUnlocked-<Version>/ (staging directory with the two mod folders).
# Writes three zips alongside it:
#   PaintUnlocked-<Version>.zip          - bundle, both mods (manual installers)
#   0_PaintUnlocked-<Version>.zip        - single mod, Vortex-friendly
#   OcbCustomTextures-<Version>.zip      - single mod, Vortex-friendly
#
# Each per-mod zip has the mod folder as its single top-level entry, which
# Vortex's 7DTD extension recognises as one mod (no double-folder nesting).
#
# Usage:
#   ./pack-release.ps1                # auto-detects highest PaintUnlocked-X.Y.Z/
#   ./pack-release.ps1 -Version 1.1.0
#   ./pack-release.ps1 -Version 1.1.0 -BundleOnly   # skip per-mod zips
#   ./pack-release.ps1 -Version 1.1.0 -PerModOnly   # skip bundle (don't touch existing)
#   ./pack-release.ps1 -Version 1.5.0 -Variant V2.6 # older-game build, see below
#
# -Variant packs ./PaintUnlocked-<Version>-<Variant>/ into PaintUnlocked-<Version>-<Variant>.zip
# and OcbCustomTextures-<Version>-<Variant>.zip. PaintUnlocked.dll is one universal build, so
# no separate 0_PaintUnlocked zip is made: the variant's copy must be byte-identical to the main
# staging dir's (checked when that dir exists). Only the fork differs - it is compiled against
# the older game's assemblies.

param(
  [string]$Version,
  [switch]$BundleOnly,
  [switch]$PerModOnly,
  [string]$Variant
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path -Parent $MyInvocation.MyCommand.Path

# Auto-detect: highest PaintUnlocked-X.Y.Z/ dir.
if (-not $Version) {
  $dirs = Get-ChildItem -Path $root -Directory -Filter 'PaintUnlocked-*' |
          Where-Object { $_.Name -match '^PaintUnlocked-(\d+\.\d+\.\d+)$' } |
          Sort-Object {[Version]($_.Name -replace '^PaintUnlocked-','')} -Descending
  if (-not $dirs) { throw "No PaintUnlocked-X.Y.Z/ staging directory found in $root" }
  $Version = $dirs[0].Name -replace '^PaintUnlocked-',''
  Write-Host "Auto-detected version: $Version"
}

$suffix = if ($Variant) { "-$Variant" } else { '' }
$staging = Join-Path $root "PaintUnlocked-$Version$suffix"
if (-not (Test-Path $staging)) { throw "Staging dir not found: $staging" }

$mods = @('0_PaintUnlocked','OcbCustomTextures')
foreach ($m in $mods) {
  $modDir = Join-Path $staging $m
  if (-not (Test-Path $modDir)) { throw "Missing mod folder: $modDir" }
  if (-not (Test-Path (Join-Path $modDir 'ModInfo.xml'))) {
    throw "Missing $m/ModInfo.xml - is this a complete build?"
  }
}

# The main menu warning has its texts in Config\: V3.x reads only the .csv, V2.6
# only the .txt. Without them the game shows the warning in English to everyone.
foreach ($f in 'Localization.csv','Localization.txt') {
  $staged = Join-Path $staging "0_PaintUnlocked\Config\$f"
  if (-not (Test-Path $staged)) { throw "Missing 0_PaintUnlocked/Config/$f - copy the repo's Config folder into staging" }
  if ((Get-FileHash $staged).Hash -ne (Get-FileHash (Join-Path $root "Config\$f")).Hash) {
    throw "0_PaintUnlocked/Config/$f differs from the repo's Config/$f"
  }
}

# Both mods are versioned together (see README "Versioning"). A mismatch here
# ships a fork whose in-game version line lies about which PaintUnlocked it
# pairs with, which is exactly what the INCOMPATIBLE-OCB diagnostic reads back
# to the user. Catch it before the zips exist.
function Get-ModInfoVersion {
  param([string]$ModName)
  $path = Join-Path (Join-Path $staging $ModName) 'ModInfo.xml'
  $node = ([xml](Get-Content $path -Raw)).xml.Version
  if (-not $node) { throw "$ModName/ModInfo.xml has no <Version> element" }
  $node.value
}

$puVersion = Get-ModInfoVersion '0_PaintUnlocked'
if ($puVersion -ne $Version) {
  throw "0_PaintUnlocked/ModInfo.xml says '$puVersion' but the release is '$Version' - bump ModInfo.xml"
}

# Fork scheme: {upstream base}.{encoded PaintUnlocked version}, four numeric
# components, e.g. 0.8.1.10402 = upstream 0.8.1 + PaintUnlocked 1.4.2. The
# fourth component is major*10000 + minor*100 + patch. It stays numeric so
# System.Version.TryParse succeeds: a non-numeric suffix like -pu1.4.2 loads
# fine but leaves Mod.Version null, which logs a warning on every boot and
# makes the mod_version() XML-patch condition read the fork as 0.0.
if ($Version -notmatch '^(?<maj>\d+)\.(?<min>\d+)\.(?<pat>\d+)$') {
  throw "Release version '$Version' is not X.Y.Z - cannot encode it into the fork version"
}
if ([int]$Matches['min'] -gt 99 -or [int]$Matches['pat'] -gt 99) {
  throw "Release version '$Version' has a minor or patch component above 99 - the fork version encoding (major*10000 + minor*100 + patch) would be ambiguous"
}
$encoded = [int]$Matches['maj'] * 10000 + [int]$Matches['min'] * 100 + [int]$Matches['pat']

$ocbVersion = Get-ModInfoVersion 'OcbCustomTextures'
if ($ocbVersion -notmatch '^(?<base>\d+\.\d+\.\d+)\.(?<enc>\d+)$') {
  throw "OcbCustomTextures/ModInfo.xml says '$ocbVersion' - expected four numeric components, '{upstream}.$encoded' (e.g. 0.8.1.$encoded)"
}
if ([int]$Matches['enc'] -ne $encoded) {
  throw "OcbCustomTextures/ModInfo.xml says '$ocbVersion' but the release is '$Version' - expected '$($Matches['base']).$encoded'"
}
Write-Host "Versions OK: PaintUnlocked $puVersion / OcbCustomTextures $ocbVersion"

# Zips the given top-level items of $BaseDir into $Destination, entry names
# relative to $BaseDir. Entries are written one by one instead of with
# ZipFile.CreateFromDirectory, which on Windows PowerShell 5.1 (.NET Framework)
# stores paths with backslashes. The zip spec only allows '/', and Linux unzip
# and some mod managers / server hosts extract '0_PaintUnlocked\ModInfo.xml' as
# one file with a backslash in its name instead of a folder.
function New-ZipFromItems {
  param([string]$BaseDir, [string[]]$Items, [string]$Destination)
  if (Test-Path $Destination) { Remove-Item $Destination -Force }
  $base = (Resolve-Path $BaseDir).Path.TrimEnd('\') + '\'
  $zip = [System.IO.Compression.ZipFile]::Open($Destination, [System.IO.Compression.ZipArchiveMode]::Create)
  try {
    foreach ($item in $Items) {
      $path = Join-Path $base $item
      $files = if (Test-Path $path -PathType Container) {
        Get-ChildItem $path -Recurse -File | Sort-Object FullName
      } else {
        Get-Item $path
      }
      foreach ($f in $files) {
        $entry = $f.FullName.Substring($base.Length).Replace('\', '/')
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
          $zip, $f.FullName, $entry, [System.IO.Compression.CompressionLevel]::Optimal
        )
      }
    }
  } finally {
    $zip.Dispose()
  }
}

function Test-ZipTopLevel {
  param([string]$Path, [string[]]$ExpectedTops)
  $z = [System.IO.Compression.ZipFile]::OpenRead($Path)
  try {
    $tops = @{}
    foreach ($e in $z.Entries) {
      if ($e.FullName.Contains('\')) {
        Write-Host "  FAIL $(Split-Path -Leaf $Path) - entry '$($e.FullName)' uses a backslash"
        throw "Zip entry with a backslash path in $Path"
      }
      $top = ($e.FullName -split '/')[0]
      if ($top) { $tops[$top] = $true }
    }
    $actual = ($tops.Keys | Sort-Object) -join ', '
    $expected = ($ExpectedTops | Sort-Object) -join ', '
    if ($actual -eq $expected) {
      $sizeKB = [math]::Round((Get-Item $Path).Length / 1024, 1)
      Write-Host ("  OK  {0,-40} top-level: {1}  ({2} KB)" -f (Split-Path -Leaf $Path), $actual, $sizeKB)
    } else {
      Write-Host "  FAIL $(Split-Path -Leaf $Path) - got [$actual] wanted [$expected]"
      throw "Zip structure mismatch in $Path"
    }
  } finally {
    $z.Dispose()
  }
}

# 1. Bundle - both mods at top level. This is the existing convention.
if (-not $PerModOnly) {
  $bundle = Join-Path $root "PaintUnlocked-$Version$suffix.zip"
  Write-Host "Building bundle: $(Split-Path -Leaf $bundle)"
  # Everything in staging goes in, so a stray file there fails the check below.
  $items = Get-ChildItem $staging | ForEach-Object Name
  New-ZipFromItems -BaseDir $staging -Items $items -Destination $bundle
  Test-ZipTopLevel -Path $bundle -ExpectedTops $mods
}

# 2. Per-mod zips - Vortex-friendly.
if (-not $BundleOnly) {
  if ($Variant) {
    $mainDll = Join-Path $root "PaintUnlocked-$Version\0_PaintUnlocked\PaintUnlocked.dll"
    $variantDll = Join-Path $staging '0_PaintUnlocked\PaintUnlocked.dll'
    if ((Test-Path $mainDll) -and (Get-FileHash $mainDll).Hash -ne (Get-FileHash $variantDll).Hash) {
      throw "PaintUnlocked.dll in $staging differs from PaintUnlocked-$Version - it must be the same universal build"
    }
  }
  foreach ($m in $mods) {
    if ($Variant -and $m -eq '0_PaintUnlocked') { continue }   # same universal zip as the main release
    $modZip = Join-Path $root "$m-$Version$suffix.zip"
    Write-Host "Building per-mod: $(Split-Path -Leaf $modZip)"
    New-ZipFromItems -BaseDir $staging -Items @($m) -Destination $modZip
    Test-ZipTopLevel -Path $modZip -ExpectedTops @($m)
  }
}

Write-Host ""
Write-Host "Release zips for v$($Version)$($suffix):"
Get-ChildItem -Path $root -Filter "*-$Version$suffix.zip" |
  Sort-Object Name |
  ForEach-Object {
    $sizeMB = [math]::Round($_.Length / 1MB, 2)
    Write-Host ("  {0,-44}  {1} MB" -f $_.Name, $sizeMB)
  }
