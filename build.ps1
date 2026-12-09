$ErrorActionPreference = "Stop"

Write-Host "=== 1. Building RunawayMPC desktop app ==="
if (Test-Path "dist") { Remove-Item -Recurse -Force "dist" }
dotnet build "src/RunawayMPC/RunawayMPC.csproj" -c Release -o "dist/app"
if ($LASTEXITCODE -ne 0) { throw "RunawayMPC build failed" }

# Keep only required runtime files
Remove-Item "dist/app/Runaway.pdb","dist/app/Microsoft.Web.WebView2.Wpf.dll" -ErrorAction SilentlyContinue
Remove-Item -Recurse -Force "dist/app/runtimes" -ErrorAction SilentlyContinue

Write-Host "=== 2. Building Uninstall.exe ==="
dotnet build "src/RunawayMPC.Uninstaller/RunawayMPC.Uninstaller.csproj" -c Release -o "dist/uninstaller"
if ($LASTEXITCODE -ne 0) { throw "Uninstaller build failed" }
Copy-Item "dist/uninstaller/Uninstall.exe" "dist/app/Uninstall.exe" -Force

Write-Host "=== 3. Copying offline webapp assets ==="
Copy-Item -Recurse -Force "webapp" "dist/app/webapp"

Write-Host "=== 4. Creating compressed payload.zip ==="
Add-Type -AssemblyName System.IO.Compression.FileSystem
$payloadZip = Join-Path (Get-Location) "dist\payload.zip"
if (Test-Path $payloadZip) { Remove-Item $payloadZip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    (Join-Path (Get-Location) "dist\app"),
    $payloadZip,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false
)
Write-Host ("Created dist/payload.zip ({0:N2} MB)" -f ((Get-Item $payloadZip).Length / 1MB))

Write-Host "=== 5. Building single-file Runaway-Setup.exe ==="
dotnet build "src/RunawayMPC.Installer/RunawayMPC.Installer.csproj" -c Release -o "dist/installer"
if ($LASTEXITCODE -ne 0) { throw "Installer build failed" }

Copy-Item "dist/installer/Runaway-Setup.exe" "Runaway-Setup.exe" -Force
$setupInfo = Get-Item "Runaway-Setup.exe"
Write-Host ("SUCCESS! Built Runaway-Setup.exe ({0:N2} MB)" -f ($setupInfo.Length / 1MB))
