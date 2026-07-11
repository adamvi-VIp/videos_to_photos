[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$projectPath = Join-Path $PSScriptRoot 'src\VideosToPhotos.App\VideosToPhotos.App.csproj'
$project = [xml](Get-Content -Raw -LiteralPath $projectPath)
$version = @($project.Project.PropertyGroup.Version)[0]
if ([string]::IsNullOrWhiteSpace($version)) { $version = '1.0.0' }

$ffmpegDir = Join-Path $PSScriptRoot 'Assets\ffmpeg\win-x64'
foreach ($name in 'ffmpeg.exe', 'ffprobe.exe') {
    if (-not (Test-Path -LiteralPath (Join-Path $ffmpegDir $name))) {
        throw "Missing $name in $ffmpegDir"
    }
}

$iscc = Get-Command ISCC.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
if (-not $iscc) {
    $iscc = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    ) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (-not $iscc) {
    throw 'Inno Setup is required. Install it once with: winget install --id JRSoftware.InnoSetup -e -s winget -i'
}

$artifacts = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'artifacts'))
$expectedArtifacts = [IO.Path]::GetFullPath("$PSScriptRoot\artifacts")
if ($artifacts -ne $expectedArtifacts) { throw "Unsafe artifacts path: $artifacts" }
if (Test-Path -LiteralPath $artifacts) { Remove-Item -LiteralPath $artifacts -Recurse -Force }
New-Item -ItemType Directory -Path $artifacts | Out-Null

$publishName = "VideosToPhotos-$version-win-x64"
$publishDir = Join-Path $artifacts $publishName
$zipPath = Join-Path $artifacts "$publishName.zip"
$setupName = "VideosToPhotos-$version-Setup"

dotnet restore 'VideosToPhotos.slnx'
if ($LASTEXITCODE) { throw 'Restore failed.' }

dotnet test 'tests\VideosToPhotos.Analysis.Tests\VideosToPhotos.Analysis.Tests.csproj' -c Release --no-restore
if ($LASTEXITCODE) { throw 'Analysis tests failed.' }

dotnet test 'tests\VideosToPhotos.Integration.Tests\VideosToPhotos.Integration.Tests.csproj' -c Release --no-restore
if ($LASTEXITCODE) { throw 'Integration tests failed.' }

dotnet publish $projectPath -c Release -r win-x64 --self-contained true `
    -p:WindowsAppSDKSelfContained=true -o $publishDir --no-restore
if ($LASTEXITCODE) { throw 'Publish failed.' }

foreach ($path in @(
    (Join-Path $publishDir 'VideosToPhotos.exe'),
    (Join-Path $publishDir 'ffmpeg\win-x64\ffmpeg.exe'),
    (Join-Path $publishDir 'ffmpeg\win-x64\ffprobe.exe')
)) {
    if (-not (Test-Path -LiteralPath $path)) { throw "Publish is missing $path" }
}

Compress-Archive -Path $publishDir -DestinationPath $zipPath -CompressionLevel Optimal

& $iscc '/Qp' "/DAppVersion=$version" "/DSourceDir=$publishDir" "/O$artifacts" "/F$setupName" `
    (Join-Path $PSScriptRoot 'installer\VideosToPhotos.iss')
if ($LASTEXITCODE) { throw 'Installer build failed.' }

Write-Host "Built:" -ForegroundColor Green
Write-Host "  $publishDir"
Write-Host "  $zipPath"
Write-Host "  $(Join-Path $artifacts "$setupName.exe")"
