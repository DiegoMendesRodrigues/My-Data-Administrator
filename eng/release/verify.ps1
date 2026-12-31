<#
.SYNOPSIS
    Checks a downloaded release file against SHA256SUMS and, with the GitHub CLI, against its build attestation.
#>
param(
    [Parameter(Mandatory)][string]$File,
    [string]$Checksums = (Join-Path (Split-Path $File -Parent) 'SHA256SUMS')
)

$ErrorActionPreference = 'Stop'
$name = Split-Path $File -Leaf
$line = Get-Content $Checksums | Where-Object { $_ -match "^[0-9a-fA-F]{64}\s+\*?$([regex]::Escape($name))$" }
if (-not $line) { throw "$name is not listed in $Checksums" }
$expected = ($line -split '\s+')[0]
if ((Get-FileHash $File -Algorithm SHA256).Hash -ne $expected) { throw "$name does not match its checksum" }
Write-Host "Checksum matches: $name"

if (Get-Command gh -ErrorAction SilentlyContinue) {
    gh attestation verify $File --repo DiegoMendesRodrigues/My-Data-Administrator
    if ($LASTEXITCODE -ne 0) { throw 'The attestation does not verify' }
}
