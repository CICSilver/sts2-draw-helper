param(
    [string]$Sts2GameDir = ""
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
Push-Location $RepoRoot

try {
    $msbuildArgs = @("-c", "Release")
    if (-not [string]::IsNullOrWhiteSpace($Sts2GameDir)) {
        $msbuildArgs += "-p:Sts2GameDir=$Sts2GameDir"
    }

    Write-Host "=== [1/4] Building MapDrawHelper.sln (Release) ===" -ForegroundColor Cyan
    & dotnet build "MapDrawHelper.sln" @msbuildArgs
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet build failed with exit code $LASTEXITCODE"
    }

    Write-Host "=== [2/4] Running headless unit & Harmony contract tests ===" -ForegroundColor Cyan
    & dotnet run --project "tests\MapDrawHelper.Tests\MapDrawHelper.Tests.csproj" -c Release --no-build
    if ($LASTEXITCODE -ne 0) {
        throw "Headless tests failed with exit code $LASTEXITCODE"
    }

    Write-Host "=== [3/4] Assembling clean dist/MapDrawHelper package ===" -ForegroundColor Cyan
    $buildOutDir = Join-Path $RepoRoot "src\MapDrawHelper\bin\Release\net9.0"
    $dllSrc = Join-Path $buildOutDir "MapDrawHelper.dll"
    $jsonSrc = Join-Path $buildOutDir "MapDrawHelper.json"

    if (-not (Test-Path $dllSrc) -or -not (Test-Path $jsonSrc)) {
        throw "Expected build artifacts missing in $buildOutDir"
    }

    $manifest = Get-Content $jsonSrc -Raw | ConvertFrom-Json
    $version = $manifest.version

    $distRoot = Join-Path $RepoRoot "dist"
    $distModDir = Join-Path $distRoot "MapDrawHelper"
    if (Test-Path $distRoot) {
        Remove-Item -Recurse -Force $distRoot
    }
    New-Item -ItemType Directory -Force -Path $distModDir | Out-Null

    Copy-Item -Path $dllSrc -Destination (Join-Path $distModDir "MapDrawHelper.dll") -Force
    Copy-Item -Path $jsonSrc -Destination (Join-Path $distModDir "MapDrawHelper.json") -Force

    $zipPath = Join-Path $distRoot "MapDrawHelper-v$version.zip"
    Compress-Archive -Path $distModDir -DestinationPath $zipPath -Force

    Write-Host "=== [4/4] Verifying clean release package ===" -ForegroundColor Cyan
    & dotnet run --project "tests\MapDrawHelper.Tests\MapDrawHelper.Tests.csproj" -c Release --no-build -- --verify-dist
    if ($LASTEXITCODE -ne 0) {
        throw "Release package verification failed with exit code $LASTEXITCODE"
    }

    Write-Host ""
    Write-Host "Release package ready:" -ForegroundColor Green
    Get-ChildItem $distModDir | ForEach-Object { Write-Host "  - $($_.FullName) ($($_.Length) bytes)" }
    Write-Host "  - $zipPath ($((Get-Item $zipPath).Length) bytes)"
}
finally {
    Pop-Location
}