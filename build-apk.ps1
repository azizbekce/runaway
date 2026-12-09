$ErrorActionPreference = "Stop"

$jbrBin = "C:\Program Files\Android\Android Studio\jbr\bin"
$sdkDir = Join-Path $env:LOCALAPPDATA "Android\Sdk"
$buildTools = Join-Path $sdkDir "build-tools\35.0.0"
$androidJar = Join-Path $sdkDir "platforms\android-35\android.jar"

$javac = Join-Path $jbrBin "javac.exe"
$keytool = Join-Path $jbrBin "keytool.exe"
$aapt2 = Join-Path $buildTools "aapt2.exe"
$d8 = Join-Path $buildTools "d8.bat"
$zipalign = Join-Path $buildTools "zipalign.exe"
$apksigner = Join-Path $buildTools "apksigner.bat"

$env:JAVA_HOME = "C:\Program Files\Android\Android Studio\jbr"
$env:PATH = "$jbrBin;$env:PATH"

$workDir = Join-Path (Get-Location) "dist\android-build"
if (Test-Path $workDir) { Remove-Item -Recurse -Force $workDir }
New-Item -ItemType Directory -Force -Path "$workDir\gen","$workDir\obj","$workDir\dex" | Out-Null

Write-Host "=== 1. Generating Android mipmap icons ==="
Add-Type -AssemblyName System.Drawing
$srcIcon = [System.Drawing.Image]::FromFile((Resolve-Path "webapp\ye\favicon-runaway.png"))
$densities = @{
  "mipmap-mdpi" = 48
  "mipmap-hdpi" = 72
  "mipmap-xhdpi" = 96
  "mipmap-xxhdpi" = 144
  "mipmap-xxxhdpi" = 192
}
foreach ($kv in $densities.GetEnumerator()) {
  $dir = Join-Path (Get-Location) "src\android\res\$($kv.Key)"
  New-Item -ItemType Directory -Force -Path $dir | Out-Null
  $sz = $kv.Value
  $bmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
  $g.DrawImage($srcIcon, 0, 0, $sz, $sz)
  $g.Dispose()
  $bmp.Save((Join-Path $dir "ic_launcher.png"), [System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Save((Join-Path $dir "ic_launcher_round.png"), [System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
}
$srcIcon.Dispose()

Write-Host "=== 2. Compiling Android resources with aapt2 ==="
& $aapt2 compile --dir "src\android\res" -o "$workDir\res.zip"
if ($LASTEXITCODE -ne 0) { throw "aapt2 compile failed" }

Write-Host "=== 3. Linking base APK & generating R.java (without -A to avoid Windows backslash bug) ==="
& $aapt2 link `
  -I $androidJar `
  --manifest "src\android\AndroidManifest.xml" `
  --java "$workDir\gen" `
  -o "$workDir\unaligned.apk" `
  "$workDir\res.zip"
if ($LASTEXITCODE -ne 0) { throw "aapt2 link failed" }

Write-Host "=== 4. Compiling Java sources ==="
$javaFiles = @(
  (Resolve-Path "src\android\java\com\azizbekce\runawaympc\MainActivity.java").Path
)
$rFiles = Get-ChildItem -Recurse "$workDir\gen" -Filter "*.java" | ForEach-Object { $_.FullName }
$allJava = $javaFiles + $rFiles
& $javac --release 8 -cp $androidJar -d "$workDir\obj" $allJava
if ($LASTEXITCODE -ne 0) { throw "javac failed" }

Write-Host "=== 5. Converting bytecode to classes.dex with d8 ==="
$classFiles = Get-ChildItem -Recurse "$workDir\obj" -Filter "*.class" | ForEach-Object { $_.FullName }
& $d8 --min-api 24 --lib $androidJar --output "$workDir\dex" $classFiles
if ($LASTEXITCODE -ne 0) { throw "d8 failed" }

Write-Host "=== 6. Packaging classes.dex and POSIX-path assets/webapp/* into APK ==="
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$webappRoot = (Resolve-Path "webapp").Path
$zip = [System.IO.Compression.ZipFile]::Open("$workDir\unaligned.apk", [System.IO.Compression.ZipArchiveMode]::Update)
try {
  $existingDex = $zip.GetEntry("classes.dex")
  if ($existingDex) { $existingDex.Delete() }
  [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
    $zip, "$workDir\dex\classes.dex", "classes.dex", [System.IO.Compression.CompressionLevel]::Optimal
  ) | Out-Null

  $assetFiles = Get-ChildItem -Recurse -File $webappRoot
  foreach ($af in $assetFiles) {
    $rel = $af.FullName.Substring($webappRoot.Length).TrimStart('\', '/').Replace('\', '/')
    $entryName = "assets/webapp/$rel"
    $comp = if ($af.Extension -in @('.mp3','.png','.woff2')) {
      [System.IO.Compression.CompressionLevel]::NoCompression
    } else {
      [System.IO.Compression.CompressionLevel]::Optimal
    }
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $af.FullName, $entryName, $comp) | Out-Null
  }
} finally {
  $zip.Dispose()
}

Write-Host "=== 7. Running zipalign ==="
& $zipalign -p -f 4 "$workDir\unaligned.apk" "$workDir\aligned.apk"
if ($LASTEXITCODE -ne 0) { throw "zipalign failed" }

Write-Host "=== 8. Signing APK with apksigner ==="
$keystore = Join-Path (Get-Location) "src\android\azizbekce.keystore"
if (-not (Test-Path $keystore)) {
  & $keytool -genkeypair -v `
    -keystore $keystore `
    -alias azizbekce `
    -keyalg RSA -keysize 2048 -validity 10000 `
    -storepass "azizbekce2026" -keypass "azizbekce2026" `
    -dname "CN=azizbekce, OU=RunawayMPC, O=azizbekce, C=UZ"
  if ($LASTEXITCODE -ne 0) { throw "keytool failed" }
}

$finalApk = Join-Path (Get-Location) "Runaway.apk"
& $apksigner sign `
  --ks $keystore `
  --ks-key-alias azizbekce `
  --ks-pass "pass:azizbekce2026" `
  --key-pass "pass:azizbekce2026" `
  --out $finalApk `
  "$workDir\aligned.apk"
if ($LASTEXITCODE -ne 0) { throw "apksigner sign failed" }

Write-Host "=== 9. Verifying APK signature, POSIX asset paths, and badging ==="
& $apksigner verify --verbose $finalApk
if ($LASTEXITCODE -ne 0) { throw "apksigner verify failed" }

$checkZip = [System.IO.Compression.ZipFile]::OpenRead($finalApk)
try {
  $badEntries = $checkZip.Entries | Where-Object { $_.FullName.Contains('\') }
  if ($badEntries.Count -gt 0) {
    throw "Found $($badEntries.Count) entries with Windows backslashes!"
  }
  $indexEntry = $checkZip.GetEntry("assets/webapp/mpc/runaway/index.html")
  if ($null -eq $indexEntry) {
    throw "Missing assets/webapp/mpc/runaway/index.html in APK!"
  }
  $assetCount = ($checkZip.Entries | Where-Object { $_.FullName.StartsWith("assets/webapp/") }).Count
  Write-Host "Verified POSIX paths OK: 0 backslashes, $assetCount webapp assets, index.html present ($($indexEntry.Length) bytes)"
} finally {
  $checkZip.Dispose()
}

$apkSize = (Get-Item $finalApk).Length / 1MB
Write-Host ("SUCCESS! Built & signed Runaway.apk ({0:N2} MB)" -f $apkSize)
& $aapt2 dump badging $finalApk | Select-Object -First 12
