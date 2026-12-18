#Requires -Version 7.3
[CmdletBinding()]
param(
    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9._-]{0,99}$')]
    [string]$Version = (git -C "$PSScriptRoot/.." rev-parse --short=12 HEAD),
    [string]$OutputDirectory = "$PSScriptRoot/../artifacts/packages",
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = (Resolve-Path -LiteralPath "$PSScriptRoot/..").Path
. "$PSScriptRoot/customer/guide.ps1"
. "$PSScriptRoot/customer/verify.ps1"

function Copy-KitFile([string]$RelativePath) {
    $destination = Join-Path $kit $RelativePath
    [IO.Directory]::CreateDirectory((Split-Path -Parent $destination)) | Out-Null
    Copy-Item -LiteralPath (Join-Path $root $RelativePath) -Destination $destination
}

function Add-DemoTemplates {
    foreach ($position in 'top', 'middle', 'bottom') {
        $layout = "layout-$position"
        Copy-KitFile "examples/$layout.json"
        Copy-KitFile "examples/$layout.batch.json"
        $folder = "$kit/examples/templates/$position"
        & "$bin/MICRForge.exe" --generate-template "$kit/examples/$layout.json" --output-dir $folder

        # Bind only the staged, unapproved demo profile to the fonts used by this build.
        $file = "examples/pdf-profiles/$layout.json"
        $profile = Get-Content -LiteralPath "$root/$file" -Raw | ConvertFrom-Json
        if ($profile.ApprovedForProduction -isnot [bool] -or $profile.ApprovedForProduction) {
            throw "Expected an unapproved profile for $layout."
        }
        $profile.TemplateSha256 = (Get-FileHash -LiteralPath "$folder/template.pdf" -Algorithm SHA256).Hash
        $profile | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath "$kit/$file"
    }

    # A printer-disabled example for customers with different Windows font versions.
    $batch = Get-Content -LiteralPath "$kit/examples/layout-bottom.batch.json" -Raw | ConvertFrom-Json
    $payments = $batch.Payments | Select-Object JobId, MergeFields
    [ordered]@{
        TemplateLayoutPath = $batch.TemplateLayoutPath
        PrintEnabled = $false
        CommonFields = $batch.CommonFields
        Payments = $payments
    } | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath "$kit/examples/layout-bottom.preprinted.json"
}

function Add-VisualStudioSample {
    $sample = "$kit/samples/CheckForgeDemo"
    foreach ($file in 'Program.cs', 'ProgrammaticBatch.cs', 'ProgrammaticLayout.cs', 'CapturePrinter.cs') {
        Copy-KitFile "samples/CheckForgeDemo/$file"
    }
    $program = Get-Content -LiteralPath "$sample/Program.cs" -Raw
    Set-Content -LiteralPath "$sample/Program.cs" -Value $program.Replace('"artifacts"', '"output"').Replace('CheckForge repository', 'extracted CheckForge folder')
    Copy-Item -LiteralPath "$PSScriptRoot/customer/CheckForgeDemo.csproj.in" -Destination "$sample/CheckForgeDemo.csproj"
    Set-Content -LiteralPath "$sample/NuGet.Config" -Value '<configuration><packageSources><clear /></packageSources></configuration>'
    dotnet new sln --format sln --name CheckForgeDemo --output $sample --no-update-check
    dotnet sln "$sample/CheckForgeDemo.sln" add "$sample/CheckForgeDemo.csproj"
}

# Use a clean publish directory. Never package a developer's local profiles, logs or jobs.
$work = [IO.Directory]::CreateTempSubdirectory('CheckForge-').FullName
try {
    $publish = "$work/publish"
    $kit = "$work/customer"
    $bin = "$kit/bin"
    $productZip = "$work/CheckForge-Windows-$Version.zip"
    $customerZip = "$work/CheckForge-Customer-$Version.zip"
    $flags = @()
    if ($NoBuild) { $flags += '--no-build' }
    dotnet publish "$root/src/MICRForge.Cli" -c Release -o $publish @flags
    [IO.Directory]::CreateDirectory($bin) | Out-Null
    foreach ($name in 'MICRForge.exe', 'MICRForge.exe.config', 'THIRD-PARTY-NOTICES.txt') {
        Copy-Item -LiteralPath "$publish/$name" -Destination $bin
    }
    Copy-Item -Path "$publish/*.dll" -Destination $bin
    [IO.Compression.ZipFile]::CreateFromDirectory($bin, $productZip)

    foreach ($file in 'examples/business-check-template.pdf', 'examples/assets/logo.png',
        'examples/assets/micr-encoding/!license.txt', 'examples/assets/micr-encoding/micrenc.ttf',
        'examples/check-single.example.json', 'examples/check-job.example.json', 'examples/check-batch.example.json',
        'examples/pdf-profiles/demo-letter.json', 'examples/layout-bottom.inline.json',
        'examples/sample-job.txt', 'profiles/dev-letter.json') {
        Copy-KitFile $file
    }
    Add-DemoTemplates
    Add-VisualStudioSample
    Write-CustomerGuide $root $kit
    [IO.Compression.ZipFile]::CreateFromDirectory($kit, $customerZip)

    Test-WindowsPackages -ProductZip $productZip -CustomerZip $customerZip -Workspace $work
    [IO.Directory]::CreateDirectory($OutputDirectory) | Out-Null
    foreach ($archive in $productZip, $customerZip) {
        Copy-Item -LiteralPath $archive -Destination $OutputDirectory
        Get-FileHash -LiteralPath (Join-Path $OutputDirectory (Split-Path $archive -Leaf)) -Algorithm SHA256
    }
}
finally {
    # Only remove the unique staging directory created above.
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
    $path = (Resolve-Path -LiteralPath $work).Path
    if ((Split-Path $path -Parent) -eq $tempRoot -and (Split-Path $path -Leaf) -like 'CheckForge-*') {
        Remove-Item -LiteralPath $path -Recurse -Force
    }
}
