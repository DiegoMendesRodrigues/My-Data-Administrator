<#
.SYNOPSIS
    Makes the MSIX package of the Microsoft Store from a published win-x64 copy. The package is not signed: the Store signs it.
#>
param(
    [string]$Source = 'artifacts/publish/win-x64',
    [string]$Output = 'artifacts/packages',
    # The Store does not accept a package version that starts with 0, so it is not always the version of the application.
    [string]$PackageVersion,
    [string]$MakeAppx = "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.0.26100.0\x64\makeappx.exe"
)

$ErrorActionPreference = 'Stop'
Set-Location (Resolve-Path (Join-Path $PSScriptRoot '../../..'))
$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version | Where-Object { $_ }
if (-not $PackageVersion) { $PackageVersion = "$version.0" }

$stage = 'artifacts/msix'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage, "$stage/Assets", $Output | Out-Null
Copy-Item "$Source/*" $stage -Recurse

Add-Type -AssemblyName System.Drawing
$logo = [System.Drawing.Image]::FromFile((Resolve-Path 'src/Presentation/Presentation.Controls/Assets/Logo/logotipo_proposta_4_256x256.png').Path)
foreach ($asset in @{ 'StoreLogo' = 50; 'Square44x44Logo' = 44; 'Square150x150Logo' = 150 }.GetEnumerator()) {
    $image = [System.Drawing.Bitmap]::new($logo, $asset.Value, $asset.Value)
    $image.Save((Join-Path (Resolve-Path $stage) "Assets/$($asset.Key).png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $image.Dispose()
}
$logo.Dispose()

(Get-Content 'eng/packaging/windows/AppxManifest.xml' -Raw).Replace('@VERSION@', $PackageVersion) |
    Set-Content "$stage/AppxManifest.xml" -Encoding utf8

$package = "$Output/MyDataAdministrator-$version-win-x64.msix"
& $MakeAppx pack /o /d $stage /p $package
if ($LASTEXITCODE -ne 0) { throw "makeappx failed with code $LASTEXITCODE" }
