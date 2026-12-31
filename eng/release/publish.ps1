<#
.SYNOPSIS
    Publishes a self-contained copy for one platform, with the helper in connector-host/ and the SBOM beside it (ADR-MDA-007).
#>
param(
    [Parameter(Mandatory)][ValidateSet('win-x64', 'linux-x64')][string]$Rid,
    [string]$Output = "artifacts/publish/$Rid",
    [switch]$Sbom
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '../..')
Set-Location $root

function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed with code $LASTEXITCODE" }
}

if (Test-Path $Output) { Remove-Item $Output -Recurse -Force }
Invoke-Dotnet restore MyDataAdministrator.sln --locked-mode
Invoke-Dotnet publish src/Desktop/Desktop/Desktop.csproj -c Release -r $Rid --self-contained true --no-restore -o $Output

# Debug symbols of the native libraries are tens of megabytes and are not shipped.
Get-ChildItem $Output -Recurse -Filter *.pdb | Remove-Item -Force

if ($Sbom) {
    Invoke-Dotnet tool restore
    Invoke-Dotnet CycloneDX src/Desktop/Desktop/Desktop.csproj -o artifacts/sbom -fn "MyDataAdministrator-$Rid.cdx.json" -F Json -rt $Rid --disable-package-restore
}

$exe = Join-Path $Output $(if ($Rid -eq 'win-x64') { 'MyDataAdministrator.exe' } else { 'MyDataAdministrator' })
if (-not (Test-Path $exe)) { throw "The application was not published: $exe" }
Write-Host "Published $Rid to $Output"
