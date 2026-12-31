# Takes the screenshots of the Microsoft Store listing, without third-party logos, into store/<language>/capturas (not versioned).
# Usage: ./generate-store-screenshots.ps1

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$previous = $env:MDA_SCREENSHOTS_WITHOUT_LOGOS
try {
    $env:MDA_SCREENSHOTS_WITHOUT_LOGOS = '1'
    & (Join-Path $PSScriptRoot 'generate-manual-screenshots.ps1') -Output artifacts/store-img
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
finally {
    $env:MDA_SCREENSHOTS_WITHOUT_LOGOS = $previous
}

$shots = 'main-window', 'editor-results', 'table-data', 'chart', 'model-diagram', 'compare-schema', 'queries-plan', 'transfer'
$languages = @{ 'pt-BR' = 'pt-BR'; 'pt-PT' = 'pt-PT'; 'en' = 'en-US'; 'es' = 'es-ES'; 'de' = 'de-DE'; 'fr' = 'fr-FR' }
foreach ($culture in $languages.Keys) {
    $target = Join-Path $root "store/$($languages[$culture])/capturas"
    New-Item -ItemType Directory -Force $target | Out-Null
    $number = 0
    foreach ($shot in $shots) {
        $number++
        Copy-Item (Join-Path $root "artifacts/store-img/$culture/$shot.png") (Join-Path $target ('{0:D2}-{1}.png' -f $number, $shot))
    }
}
