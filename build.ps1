param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [switch]$RunTests,
    [switch]$LaunchApp
)

$msbuild = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
if (-not (Test-Path $msbuild)) {
    throw "MSBuild not found at $msbuild"
}

& $msbuild "$PSScriptRoot\StorageCleaner.sln" /p:Configuration=$Configuration /nologo
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

if ($RunTests) {
    & "$PSScriptRoot\tests\StorageCleaner.Tests\bin\$Configuration\StorageCleaner.Tests.exe"
    if ($LASTEXITCODE -ne 0) {
        exit $LASTEXITCODE
    }
}

if ($LaunchApp) {
    Start-Process "$PSScriptRoot\src\StorageCleaner.App\bin\$Configuration\StorageCleaner.exe"
}
