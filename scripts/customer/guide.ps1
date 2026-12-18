# Adapt the same illustrated guide used by the repository to the extracted kit.
function Write-CustomerGuide([string]$Root, [string]$Kit) {
    $docs = Join-Path $Kit 'docs'
    New-Item -ItemType Directory -Path $docs | Out-Null
    $guide = Get-Content -LiteralPath "$Root/docs/GettingStarted.html" -Raw
    $guide = $guide.Replace('href="../', 'href="').Replace('href="TemplatePreview.html"', 'href="docs/TemplatePreview.html"')
    $guide = $guide.Replace('href="BusinessCheckTemplate.md"', 'href="docs/BusinessCheckTemplate.html"')
    $guide = $guide.Replace('CheckForge.slnx', 'START-HERE.html').Replace('artifacts\windows-release', 'bin')
    $guide = $guide.Replace('project folders', 'extracted folders').Replace('project root', 'extracted folder')
    $guide = $guide.Replace('project folder', 'extracted folder').Replace('artifacts\', 'output\').Replace('../artifacts/', '../output/')
    $guide = $guide.Replace('<h2>Quick start</h2>', '<h2>Quick start</h2><p><strong>Extract the entire ZIP first.</strong> Keep the folders together. Open this guide from the extracted folder, where you can save preview files.</p>')
    $guide = $guide.Replace('the <a href="#build">build prerequisites</a>', 'the .NET Framework 4.8.1 targeting pack. The sample references the supplied DLLs in <code>bin</code>')
    $guide = $guide.Replace('Verify the release path or <a href="#build">build the EXE</a>.', '<a href="#build">Check the extracted files</a>.')
    $guide = $guide -replace '(?s)<details id="build">.*?</details>', @'
<details id="build"><summary>Missing the EXE?</summary><p>Look for <code>bin\MICRForge.exe</code> next to its configuration file and DLLs. If files are missing, extract the full ZIP again or contact your administrator.</p></details>
'@
    $guide = $guide.Replace('<h3>Use a layout file with the payments</h3>', @'
<p><strong>Blank PDFs</strong> · <a href="examples/templates/top/template.pdf">Top</a> · <a href="examples/templates/middle/template.pdf">Middle</a> · <a href="examples/templates/bottom/template.pdf">Bottom</a>. Each folder includes a <code>template-report.json</code> with the PDF hash and field positions.</p>
<p>Different Windows font versions can cause a template hash mismatch. For a layout preview without MICR, use <a href="examples/layout-bottom.preprinted.json">layout-bottom.preprinted.json</a> in the first command below. This sample has printing disabled. Keep the demo profiles unapproved.</p>
<h3>Use a layout file with the payments</h3>
'@)
    $guide = $guide.Replace('</head>', '<style>@media print{#results td,#results th{padding:4pt 6pt}#templates p{margin:5pt 0;line-height:1.3}}</style></head>')
    $guide = $guide.Replace('</section></main>', @'
<h3>Technical references</h3>
<p><a href="docs/CLI.html">Command line</a> · <a href="docs/LibraryIntegration.html">C# library</a> · <a href="docs/TemplateGeneratorPlan.html">Layout specification</a> · <a href="docs/BusinessCheckTemplate.html">PDF calibration</a> · <a href="docs/PrinterQualification.html">PCL qualification</a></p>
<p><a href="bin/THIRD-PARTY-NOTICES.txt">Software notices</a> · <a href="examples/assets/micr-encoding/!license.txt">Demo MICR font license</a>. The font is for the free demo. Its license restricts charging for distribution, including as part of a bundle.</p>
</section></main>
'@)
    Set-Content -LiteralPath "$Kit/START-HERE.html" -Value $guide -Encoding utf8NoBOM

    $preview = Get-Content -LiteralPath "$Root/docs/TemplatePreview.html" -Raw
    Set-Content -LiteralPath "$docs/TemplatePreview.html" -Value $preview.Replace('TemplateGeneratorPlan.md', 'TemplateGeneratorPlan.html')
    foreach ($name in 'BusinessCheckTemplate', 'CLI', 'LibraryIntegration', 'PrinterQualification', 'TemplateGeneratorPlan') {
        $source = Get-Content -LiteralPath "$Root/docs/$name.md" -Raw
        if ($name -eq 'TemplateGeneratorPlan') {
            # Keep the customer-facing layout reference. The build/test plan and Mermaid source stay in the repo.
            $source = $source -replace '(?s)## 1\. How it works.*?\*\*Example\.', '**Example.'
            $source = $source -replace '(?s)## 4\. Visual acceptance test.*$', ''
            $source = $source.Replace('Phase 2 · PDF template generator', 'PDF template generator').Replace('Implementation and acceptance guide', 'Layout reference')
            $source = $source.Replace('## 2. Layout contract', '## Layout contract').Replace('## 3. Run the generator', '## Run the generator')
        }
        $source = $source -replace 'repository root after publishing into .artifacts\\windows-release.', 'extracted folder'
        $source = $source.Replace('project root', 'extracted folder').Replace('The repository includes', 'This kit includes')
        $source = $source.Replace('artifacts\windows-release', 'bin').Replace('artifacts\', 'output\').Replace('../artifacts/', '../output/')
        $source = $source -replace '(?m)^MICRForge.exe ', '.\bin\MICRForge.exe '
        $source = $source.Replace('GettingStarted.md#submit-several-payments-from-c-without-a-job-file', '../START-HERE.html#programmatic')
        $source = $source -replace '\.md(?=[)#])', '.html'
        $body = (ConvertFrom-Markdown -InputObject $source).Html
        $title = ($source -split '\r?\n')[0].TrimStart('#', ' ')
        Set-Content -LiteralPath "$docs/$name.html" -Value @"
<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>CheckForge · $title</title>
<style>
body{font:16px/1.6 "Segoe UI",sans-serif;color:#18342e;max-width:58rem;margin:2rem auto;padding:0 5%;overflow-wrap:anywhere}
a,h2,h3{color:#075545}h1{font:2.25rem Georgia,serif}h2{margin-top:2rem}pre{padding:1em;white-space:pre-wrap}
pre,code,th{background:#eff5f3}table{border-collapse:collapse;display:block;overflow-x:auto}td,th{border:1px solid #c7d7d1;padding:.5em;text-align:left}
</style><a href="../START-HERE.html">← CheckForge user guide</a>
$body
</html>
"@
    }
}
