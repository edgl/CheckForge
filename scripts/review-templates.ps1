# Create a fresh local review from synthetic data and an in-memory print transport.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$destination = Join-Path $root ("artifacts\template-review-" + [guid]::NewGuid().ToString("N"))
$previous = $env:MICRFORGE_TEMPLATE_REVIEW
try {
    $env:MICRFORGE_TEMPLATE_REVIEW = $destination
    dotnet test "$root\tests\MICRForge.UnitTests" -c Release --no-restore --filter 'FullyQualifiedName~AllSourcesGiveMatchingPreviewsAndCaptureRouting'
    if ($LASTEXITCODE -ne 0) { throw 'Template comparison failed. See test output above.' }
    Copy-Item -LiteralPath "$PSScriptRoot\template-review.html" -Destination "$destination\index.html"
    Write-Output "Open $destination\index.html"
}
finally {
    $env:MICRFORGE_TEMPLATE_REVIEW = $previous
}
