# Makes the Microsoft Store package of Church Countdown Timer: dist\ChurchCountdownTimer.msix
# Run BuildAndDeploy.bat first. Microsoft signs the package after checking it, so people never see the "unknown publisher" warning.
# Name, Publisher and PublisherDisplayName come from Partner Center: the app's page, Product management, Product identity.
param(
  [string]$Name = "mrvutter.ChurchCountdownTimer",
  [string]$Publisher = "CN=00000000-0000-0000-0000-000000000000",
  [string]$PublisherDisplayName = "mrvutter"
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot
$publish = Join-Path $root "publish"
$exe = Join-Path $publish "ChurchCountdownTimer.exe"
if (-not (Test-Path $exe)) { throw "Run BuildAndDeploy.bat first." }
$makeappx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\makeappx.exe" | Sort-Object { [version]$_.Directory.Parent.Name } | Select-Object -Last 1
if (-not $makeappx) { throw "The Windows SDK is not installed: https://developer.microsoft.com/windows/downloads/windows-sdk" }
$v = (Get-Item $exe).VersionInfo
$version = "$($v.FileMajorPart).$($v.FileMinorPart).$($v.FileBuildPart).0"
$esc = { param($s) [Security.SecurityElement]::Escape($s) }

$work = Join-Path $root "publish-store"
New-Item -ItemType Directory -Force $work | Out-Null
$manifest = Join-Path $work "AppxManifest.xml"
@"
<?xml version="1.0" encoding="utf-8"?>
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10" xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10" xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities" IgnorableNamespaces="uap rescap">
  <Identity Name="$(& $esc $Name)" Publisher="$(& $esc $Publisher)" Version="$version" ProcessorArchitecture="x64" />
  <Properties>
    <DisplayName>Church Countdown Timer</DisplayName>
    <PublisherDisplayName>$(& $esc $PublisherDisplayName)</PublisherDisplayName>
    <Logo>Assets\StoreLogo.png</Logo>
  </Properties>
  <Dependencies>
    <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.17763.0" MaxVersionTested="10.0.26100.0" />
  </Dependencies>
  <Resources><Resource Language="en-us" /></Resources>
  <Applications>
    <Application Id="App" Executable="ChurchCountdownTimer.exe" EntryPoint="Windows.FullTrustApplication">
      <uap:VisualElements DisplayName="Church Countdown Timer" Description="Countdown timer for services and events, with its own projector screen" BackgroundColor="transparent" Square150x150Logo="Assets\Square150x150Logo.png" Square44x44Logo="Assets\Square44x44Logo.png" />
    </Application>
  </Applications>
  <Capabilities>
    <rescap:Capability Name="runFullTrust" />
  </Capabilities>
</Package>
"@ | Set-Content $manifest -Encoding utf8

$map = @('[Files]', "`"$manifest`" `"AppxManifest.xml`"")
$map += Get-ChildItem $publish -Recurse -File | Where-Object Extension -ne ".pdb" | ForEach-Object { "`"$($_.FullName)`" `"$($_.FullName.Substring($publish.Length + 1))`"" }
$map += Get-ChildItem (Join-Path $PSScriptRoot "store") -File | ForEach-Object { "`"$($_.FullName)`" `"Assets\$($_.Name)`"" }
$list = Join-Path $work "files.txt"
$map | Set-Content $list -Encoding utf8
$out = Join-Path $root "dist\ChurchCountdownTimer.msix"
& $makeappx.FullName pack /o /f $list /p $out | Select-Object -Last 2
if ($LASTEXITCODE) { throw "The package was not made." }
