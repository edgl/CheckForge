param(
	[string]$OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts\pdfbox-distribution')
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if ([System.IO.Path]::IsPathRooted($OutputDirectory)) {
	$outputPath = [System.IO.Path]::GetFullPath($OutputDirectory)
} else {
	$outputPath = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot $OutputDirectory))
}
if ($outputPath -eq $repositoryRoot) {
	throw 'The distribution output directory cannot be the repository root.'
}
if (Test-Path -LiteralPath $outputPath) {
	if (Get-ChildItem -LiteralPath $outputPath -Force | Select-Object -First 1) {
		throw 'The distribution output directory must be empty.'
	}
} else {
	New-Item -ItemType Directory -Path $outputPath | Out-Null
}

$maven = Get-Command mvn -ErrorAction Stop
$bridgeProject = Join-Path $repositoryRoot 'java\MICRForge.PdfBoxBridge\pom.xml'
& $maven.Source --batch-mode --file $bridgeProject clean package
if ($LASTEXITCODE -ne 0) {
	throw "PDFBox bridge build failed with exit code $LASTEXITCODE."
}

$cliProject = Join-Path $repositoryRoot 'src\MICRForge.Cli\MICRForge.Cli.csproj'
& dotnet publish $cliProject --configuration Release --output $outputPath
if ($LASTEXITCODE -ne 0) {
	throw "MICRForge publish failed with exit code $LASTEXITCODE."
}

$bridgeJar = Join-Path $repositoryRoot 'java\MICRForge.PdfBoxBridge\target\MICRForge.PdfBoxBridge.jar'
if (-not (Test-Path -LiteralPath $bridgeJar)) {
	throw 'The PDFBox bridge JAR was not produced by Maven.'
}
$pdfBoxDirectory = Join-Path $outputPath 'pdfbox'
New-Item -ItemType Directory -Path $pdfBoxDirectory -Force | Out-Null
Copy-Item -LiteralPath $bridgeJar -Destination (Join-Path $pdfBoxDirectory 'MICRForge.PdfBoxBridge.jar') -Force
Copy-Item -LiteralPath (Join-Path $repositoryRoot 'THIRD-PARTY-NOTICES.txt') -Destination $outputPath

$runtimeUrl = 'https://github.com/adoptium/temurin17-binaries/releases/download/jdk-17.0.21.1%2B2/OpenJDK17U-jre_x64_windows_hotspot_17.0.21.1_2.zip'
$runtimeSha256 = '739d8f2fd286dc2736d55cc8c9260980baefd275ad48cda242335bb0f08e0795'
$temporaryDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ('MICRForge-Temurin-' + [Guid]::NewGuid().ToString('N'))
$archivePath = Join-Path $temporaryDirectory 'temurin-jre.zip'
$extractPath = Join-Path $temporaryDirectory 'extracted'
New-Item -ItemType Directory -Path $temporaryDirectory | Out-Null
try {
	Invoke-WebRequest -Uri $runtimeUrl -OutFile $archivePath
	$actualSha256 = (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash.ToLowerInvariant()
	if ($actualSha256 -ne $runtimeSha256) {
		throw 'The downloaded Temurin runtime did not match its pinned SHA-256 checksum.'
	}

	Expand-Archive -LiteralPath $archivePath -DestinationPath $extractPath
	$javaExecutable = Get-ChildItem -LiteralPath $extractPath -Filter java.exe -Recurse | Select-Object -First 1
	if ($null -eq $javaExecutable) {
		throw 'The Temurin archive did not contain java.exe.'
	}
	$runtimeRoot = Split-Path (Split-Path $javaExecutable.FullName -Parent) -Parent
	$runtimeDirectory = Join-Path $outputPath 'pdfbox-runtime'
	New-Item -ItemType Directory -Path $runtimeDirectory | Out-Null
	Copy-Item -Path (Join-Path $runtimeRoot '*') -Destination $runtimeDirectory -Recurse
} finally {
	Remove-Item -LiteralPath $temporaryDirectory -Recurse -Force
}

if (-not (Test-Path -LiteralPath (Join-Path $outputPath 'pdfbox-runtime\bin\java.exe'))) {
	throw 'The bundled Java runtime is incomplete.'
}
Write-Output "MICRForge distribution created at $outputPath"