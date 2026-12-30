# Takes the screenshots of the user manual in the six languages.
# Usage: ./generate-manual-screenshots.ps1 [-Output <folder>]   (default: artifacts/manual-img)
param([string] $Output = 'artifacts/manual-img')

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Push-Location $root
$previous = $env:MDA_MANUAL_SCREENSHOTS, $env:MDA_MANUAL_CULTURE
$failed = @()
try {
    foreach ($culture in 'pt-BR', 'pt-PT', 'en', 'es', 'de', 'fr') {
        Write-Host "== $culture"
        $env:MDA_MANUAL_SCREENSHOTS = $Output
        $env:MDA_MANUAL_CULTURE = $culture
        dotnet test --project tests/UI/UI.Smoke/UI.Smoke.csproj -c Release --filter-class '*ManualScreenshots'
        if ($LASTEXITCODE -ne 0) { $failed += $culture }
    }
}
finally {
    $env:MDA_MANUAL_SCREENSHOTS, $env:MDA_MANUAL_CULTURE = $previous
    Pop-Location
}

if ($failed.Count -gt 0) {
    Write-Error "Screenshots failed for: $($failed -join ', ')"
    exit 1
}
