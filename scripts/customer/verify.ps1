function Test-GuideLinks([string]$Kit) {
    foreach ($page in Get-ChildItem -LiteralPath $Kit -Recurse -File -Filter '*.html') {
        $html = Get-Content -LiteralPath $page.FullName -Raw
        if ($html -match 'CheckForge\.slnx|artifacts[\\/]|[\\/]src[\\/]MICRForge') {
            throw "Repository-only path in $($page.Name)."
        }
        foreach ($link in [regex]::Matches($html, '<a\s[^>]*href="([^"]+)"')) {
            $href = $link.Groups[1].Value
            if ($href -match '^https?://') { continue }
            $file, $fragment = $href.Split('#', 2)
            $target = if ($file) { Join-Path $page.DirectoryName $file } else { $page.FullName }
            if (!(Test-Path -LiteralPath $target)) { throw "Broken link in $($page.Name) to $href." }
            if ($fragment -and !(Get-Content -LiteralPath $target -Raw).Contains('id="' + $fragment + '"')) {
                throw "Missing anchor in $($page.Name) for $href."
            }
        }
    }
}

function Test-WindowsPackages([string]$ProductZip, [string]$CustomerZip, [string]$Workspace) {
    $product = "$Workspace/Product files"
    $kit = "$Workspace/Extracted kit"
    [IO.Compression.ZipFile]::ExtractToDirectory($ProductZip, $product)
    [IO.Compression.ZipFile]::ExtractToDirectory($CustomerZip, $kit)
    foreach ($name in 'MICRForge.exe', 'MICRForge.exe.config', 'MICRForge.Pdf.dll', 'MICRForge.Printers.dll',
        'MICRForge.Core.dll', 'MICRForge.Pcl.dll', 'Newtonsoft.Json.dll', 'PdfSharp-gdi.dll', 'THIRD-PARTY-NOTICES.txt') {
        if (!(Test-Path -LiteralPath "$product/$name" -PathType Leaf)) { throw "Missing product file $name." }
    }
    foreach ($file in Get-ChildItem -LiteralPath $product -File) {
        if ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath "$kit/bin/$($file.Name)").Hash) {
            throw "Kits contain different versions of $($file.Name)."
        }
    }
    Test-GuideLinks $kit
    foreach ($file in Get-ChildItem "$kit/examples/pdf-profiles", "$kit/profiles" -Filter '*.json') {
        $profile = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
        if ($profile.ApprovedForProduction -isnot [bool] -or $profile.ApprovedForProduction) {
            throw "Unexpected approval in $($file.Name)."
        }
    }

    & "$product/MICRForge.exe" --generate-template "$kit/examples/layout-bottom.json" --output-dir "$Workspace/generated"
    & "$product/MICRForge.exe" --profile "$kit/profiles/dev-letter.json" --data-file "$kit/examples/sample-job.txt" --validate
    foreach ($position in 'top', 'middle', 'bottom') {
        $folder = "$kit/examples/templates/$position"
        $report = Get-Content -LiteralPath "$folder/template-report.json" -Raw | ConvertFrom-Json
        if ($report.TemplateSha256 -ne (Get-FileHash -LiteralPath "$folder/template.pdf").Hash) {
            throw "Template report does not match $position PDF."
        }
    }
    $cases = @{
        'check-single.example' = 1
        'check-job.example' = 3
        'check-batch.example' = 5
        'layout-top.batch' = 3
        'layout-middle.batch' = 3
        'layout-bottom.batch' = 3
        'layout-bottom.inline' = 3
        'layout-bottom.preprinted' = 3
    }
    foreach ($key in $cases.Keys) {
        $output = "$Workspace/previews/$key"
        & "$kit/bin/MICRForge.exe" --config "$kit/examples/$key.json" --preview-dir $output
        foreach ($file in 'check-preview.pdf', 'void-copy.pdf') {
            if (@(Get-ChildItem -LiteralPath $output -File -Recurse -Filter $file).Count -ne $cases[$key]) {
                throw "Wrong $file count for $key."
            }
        }
    }
    $sample = "$kit/samples/CheckForgeDemo"
    dotnet build "$sample/CheckForgeDemo.sln" -c Debug -v:q
    $demo = "$sample/bin/Debug/net481/CheckForgeDemo.exe"
    & $demo
    & $demo --batch
    & $demo --layout
    foreach ($mode in 'preview', 'batch', 'layout') {
        $expected = if ($mode -eq 'preview') { 2 } else { 6 }
        if (@(Get-ChildItem -LiteralPath "$kit/output/demo-$mode" -Recurse -Filter '*.pdf').Count -ne $expected) {
            throw "Unexpected output from the $mode demo."
        }
    }
}
