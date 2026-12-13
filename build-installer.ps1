param(
    [switch]$SkipTests,
    [switch]$VerifyInstaller
)

$ErrorActionPreference = "Stop"
$msbuild = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
if (-not (Test-Path $msbuild)) {
    throw "MSBuild not found at $msbuild"
}

Write-Host "[1/4] Building StorageCleaner solution (Release)..." -ForegroundColor Cyan
& $msbuild "$PSScriptRoot\StorageCleaner.sln" /p:Configuration=Release /nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if (-not $SkipTests) {
    Write-Host "[2/4] Running unit tests..." -ForegroundColor Cyan
    & "$PSScriptRoot\tests\StorageCleaner.Tests\bin\Release\StorageCleaner.Tests.exe"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$appBin = "$PSScriptRoot\src\StorageCleaner.App\bin\Release"
$distDir = "$PSScriptRoot\dist"
$stagingDir = "$distDir\staging"
$payloadZip = "$PSScriptRoot\src\StorageCleaner.Setup\payload.zip"
$portableZip = "$distDir\StorageCleaner-Portable-v1.0.0.zip"
$setupOut = "$distDir\StorageCleaner-Setup.exe"

if (Test-Path $stagingDir) { Remove-Item $stagingDir -Recurse -Force }
New-Item -ItemType Directory -Path "$stagingDir\Config" -Force | Out-Null

Copy-Item "$appBin\StorageCleaner.exe" "$stagingDir\" -Force
Copy-Item "$appBin\StorageCleaner.Core.dll" "$stagingDir\" -Force
Copy-Item "$appBin\Config\rules.json" "$stagingDir\Config\" -Force
Copy-Item "$PSScriptRoot\README.md" "$stagingDir\" -Force

Write-Host "[3/4] Creating payload & portable ZIP..." -ForegroundColor Cyan
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path $payloadZip) { Remove-Item $payloadZip -Force }
if (Test-Path $portableZip) { Remove-Item $portableZip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory($stagingDir, $payloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
[System.IO.Compression.ZipFile]::CreateFromDirectory($stagingDir, $portableZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "[4/4] Building standalone StorageCleaner-Setup.exe..." -ForegroundColor Cyan
& $msbuild "$PSScriptRoot\src\StorageCleaner.Setup\StorageCleaner.Setup.csproj" /p:Configuration=Release /nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Copy-Item "$PSScriptRoot\src\StorageCleaner.Setup\bin\Release\StorageCleaner-Setup.exe" $setupOut -Force
Remove-Item $stagingDir -Recurse -Force

$setupSizeKB = [Math]::Round((Get-Item $setupOut).Length / 1KB, 1)
$zipSizeKB = [Math]::Round((Get-Item $portableZip).Length / 1KB, 1)
Write-Host ""
Write-Host "Build complete!" -ForegroundColor Green
Write-Host "  Installer : $setupOut ($setupSizeKB KB)"
Write-Host "  Portable  : $portableZip ($zipSizeKB KB)"

if ($VerifyInstaller) {
    Write-Host ""
    Write-Host "Verifying isolated install -> run -> uninstall..." -ForegroundColor Cyan
    $testInstallDir = Join-Path $env:TEMP ("StorageCleaner_InstallTest_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
    try {
        $p1 = Start-Process -FilePath $setupOut -ArgumentList @("--silent", "--dir", $testInstallDir, "--no-shortcuts", "--no-registry") -PassThru
        if (-not $p1.WaitForExit(15000) -or $p1.ExitCode -ne 0) {
            throw "Silent install failed (exit code: $($p1.ExitCode))"
        }

        foreach ($req in @("StorageCleaner.exe", "StorageCleaner.Core.dll", "Config\rules.json", "Uninstall.exe")) {
            $fullReq = Join-Path $testInstallDir $req
            if (-not (Test-Path $fullReq)) {
                throw "Missing installed file: $fullReq"
            }
        }

        $installedExe = Join-Path $testInstallDir "StorageCleaner.exe"
        $pApp = Start-Process -FilePath $installedExe -ArgumentList "--verify-ui" -PassThru
        if (-not $pApp.WaitForExit(10000) -or $pApp.ExitCode -ne 0) {
            throw "Installed app UI verification failed (exit code: $($pApp.ExitCode))"
        }

        $uninstallerExe = Join-Path $testInstallDir "Uninstall.exe"
        $p2 = Start-Process -FilePath $uninstallerExe -ArgumentList @("--uninstall", "--silent", "--dir", $testInstallDir, "--no-shortcuts", "--no-registry") -PassThru
        if (-not $p2.WaitForExit(15000) -or $p2.ExitCode -ne 0) {
            throw "Silent uninstall failed (exit code: $($p2.ExitCode))"
        }

        Start-Sleep -Seconds 3
        if (Test-Path $testInstallDir) {
            throw "Install directory was not removed by uninstaller: $testInstallDir"
        }

        Write-Host "[PASS] Isolated install, installed app UI smoke test, and clean uninstall verified!" -ForegroundColor Green
    }
    finally {
        if (Test-Path $testInstallDir) {
            Remove-Item $testInstallDir -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}
