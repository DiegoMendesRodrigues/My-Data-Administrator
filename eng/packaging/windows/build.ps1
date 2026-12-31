<#
.SYNOPSIS
    Makes the portable ZIP and the Inno Setup installer from a published win-x64 copy.
#>
param(
    [string]$Source = 'artifacts/publish/win-x64',
    [string]$Output = 'artifacts/packages',
    [string]$InnoCompiler = "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe"
)

$ErrorActionPreference = 'Stop'
Set-Location (Resolve-Path (Join-Path $PSScriptRoot '../../..'))
$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version | Where-Object { $_ }
New-Item -ItemType Directory -Force $Output | Out-Null

Compress-Archive -Path "$Source/*" -DestinationPath "$Output/MyDataAdministrator-$version-win-x64-portable.zip" -Force

# The installer shows the license of the application and the terms that the Microsoft and Oracle libraries ask to be passed on.
$license = "$Output/installer-license.txt"
$parts = @((Resolve-Path LICENSE).Path) + (Get-ChildItem "$Source/licenses/Microsoft.Data.SqlClient.SNI.runtime", "$Source/licenses/Oracle.ManagedDataAccess.Core" -File -ErrorAction Stop | ForEach-Object FullName)
$parts | ForEach-Object { "==== $(Split-Path (Split-Path $_ -Parent) -Leaf) / $(Split-Path $_ -Leaf) ====`r`n"; Get-Content $_ -Raw } | Set-Content $license -Encoding utf8BOM

& $InnoCompiler "/DAppVersion=$version" "/DSourceDir=$(Resolve-Path $Source)" "/DOutputDir=$(Resolve-Path $Output)" "/DLicenseFile=$(Resolve-Path $license)" eng/packaging/windows/MyDataAdministrator.iss
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed with code $LASTEXITCODE" }
Remove-Item $license
