<#
.SYNOPSIS
    FoodCycle sunum demosunu açar: varsayılan olarak her çalıştırmada yeni ve boş bir demo veri tabanıyla; istenirse önceki bir demo
    dosyasıyla devam eder.

.DESCRIPTION
    Varsayılan: geçici klasörde (%TEMP%\FoodCycle-sunum\<tarih-saat>) yeni bir demo veri tabanı dosyası seçer ve uygulamayı
    "--demo --database <dosya>" seçenekleriyle başlatır. Her çalıştırma ayrı bir dosya kullandığından önceki demoda girilen kayıtlar
    yeni demoda görünmez; silinmezler, kendi klasörlerinde kalırlar.

    -Devam: en son değiştirilen demo dosyasıyla devam eder (önceki kayıtlar görünür).
    -Veritabani <dosya>: verilen demo dosyasıyla devam eder.
    -Liste: önceki demo dosyalarını listeler, uygulamayı açmaz.
    -ParolaDosyasi: yeni demo hesaplarının parolalarını ayrıca demo dosyasının yanındaki demo-hesaplari.txt dosyasına yazar (isteğe bağlı).
    -ParolaDosyalariniSil: %TEMP%\FoodCycle-sunum altındaki bütün demo-hesaplari.txt dosyalarını siler; demo veri tabanlarına dokunmaz.

    Üretim veri tabanı (%LOCALAPPDATA%\FoodCycle\foodcycle.db) kullanılmaz ve değiştirilmez. Demo hesaplarının parolaları yalnızca dosya
    ilk oluşturulduğunda rastgele üretilir ve "Demo hesapları" penceresinde gösterilir; veri tabanında yalnızca özetleri saklanır. Parola
    dosyası yalnızca -ParolaDosyasi verilirse yazılır; dosyayı yalnızca geçerli Windows kullanıcısı okuyabilir, depoya ve teslim paketine
    girmez. Parola dosyası olmayan bir demoyla devam etmek hata değildir; o zaman not edilen parolalar kullanılır. Açık dosyanın tam yolu giriş penceresinde ve ana pencerenin durum satırında yazılıdır.

.PARAMETER NoBuild
    Çözüm önceden derlenmişse derleme adımını atlar.

.PARAMETER Devam
    En son değiştirilen demo dosyasıyla devam eder.

.PARAMETER Veritabani
    Devam edilecek demo dosyasının yolu.

.PARAMETER Liste
    Önceki demo dosyalarını en yeniden eskiye listeler.

.PARAMETER ParolaDosyasi
    Yeni demo hesaplarının parolalarını demo dosyasının yanındaki demo-hesaplari.txt dosyasına da yazar.

.PARAMETER ParolaDosyalariniSil
    Önceki demoların parola dosyalarını siler ve çıkar.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\demo-baslat.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\demo-baslat.ps1 -Devam

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\demo-baslat.ps1 -ParolaDosyalariniSil
#>
param(
    [switch]$NoBuild,
    [switch]$Devam,
    [string]$Veritabani,
    [switch]$Liste,
    [switch]$ParolaDosyasi,
    [switch]$ParolaDosyalariniSil
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$demoRoot = Join-Path $env:TEMP 'FoodCycle-sunum'

function Get-DemoFiles {
    if (-not (Test-Path -LiteralPath $demoRoot)) {
        return @()
    }

    return @(Get-ChildItem -LiteralPath $demoRoot -Directory |
        ForEach-Object { Join-Path $_.FullName 'demo.db' } |
        Where-Object { Test-Path -LiteralPath $_ } |
        ForEach-Object { Get-Item -LiteralPath $_ } |
        Sort-Object LastWriteTime -Descending)
}

if ($Liste) {
    $files = Get-DemoFiles
    if ($files.Count -eq 0) {
        Write-Host "Önceki demo dosyası yok ($demoRoot)."
    }
    else {
        Write-Host "Önceki demo dosyaları (en son değiştirilen üstte):"
        foreach ($file in $files) {
            Write-Host ("  {0:dd.MM.yyyy HH:mm}  {1}" -f $file.LastWriteTime, $file.FullName)
        }
        Write-Host "Devam etmek için: -Devam (en üstteki) veya -Veritabani <dosya>"
    }
    exit 0
}

if ($ParolaDosyalariniSil) {
    $passwordFiles = @()
    if (Test-Path -LiteralPath $demoRoot) {
        $passwordFiles = @(Get-ChildItem -LiteralPath $demoRoot -Directory |
            ForEach-Object { Join-Path $_.FullName 'demo-hesaplari.txt' } |
            Where-Object { Test-Path -LiteralPath $_ })
    }
    foreach ($passwordFile in $passwordFiles) {
        Remove-Item -LiteralPath $passwordFile -Force
    }
    Write-Host ("{0} parola dosyası silindi. Demo veri tabanları silinmedi." -f $passwordFiles.Count)
    exit 0
}

if ($Devam -and $Veritabani) {
    throw "-Devam ve -Veritabani birlikte kullanılamaz."
}

if ($Veritabani) {
    $database = [System.IO.Path]::GetFullPath($Veritabani)
    if (-not (Test-Path -LiteralPath $database)) {
        throw "Demo dosyası bulunamadı: $database"
    }
    $mode = 'devam'
}
elseif ($Devam) {
    $latest = Get-DemoFiles | Select-Object -First 1
    if ($null -eq $latest) {
        throw "Devam edilecek demo dosyası yok ($demoRoot). Yeni demo için seçeneksiz çalıştırın."
    }
    $database = $latest.FullName
    $mode = 'devam'
}
else {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $folder = Join-Path $demoRoot $stamp
    New-Item -ItemType Directory -Path $folder | Out-Null
    $database = Join-Path $folder 'demo.db'
    $mode = 'yeni'
}

Write-Host "FoodCycle sunum demosu"
Write-Host "Demo veri tabanı: $database"
if ($mode -eq 'yeni') {
    if ($ParolaDosyasi) {
        Write-Host "Yeni ve boş demo. Açılışta demo hesaplarının parolaları gösterilir ve yalnızca sizin okuyabileceğiniz demo-hesaplari.txt dosyasına da yazılır."
        Write-Host "Demodan sonra silmek için: -ParolaDosyalariniSil"
    }
    else {
        Write-Host "Yeni ve boş demo. Açılışta demo hesaplarının parolaları bir kez gösterilir; dosyaya yazılmaları için -ParolaDosyasi ekleyin."
    }
    Write-Host "Önceki demolar silinmedi; listelemek için -Liste, son demoyla devam etmek için -Devam kullanın."
}
else {
    Write-Host "Önceki demoyla devam ediliyor; o demoda girilen kayıtlar görünür."
    $credentials = Join-Path (Split-Path -Parent $database) 'demo-hesaplari.txt'
    if (Test-Path -LiteralPath $credentials) {
        Write-Host "Demo hesaplarının parolaları: $credentials"
    }
    else {
        Write-Host "Bu demo için parola dosyası yok (hata değildir); parolalar dosya ilk oluşturulduğunda not edilenlerdir."
    }
}

$dotnetArgs = @('run', '--project', (Join-Path $root 'FoodCycle.AppHost'))
if ($NoBuild) {
    $dotnetArgs += '--no-build'
}

$dotnetArgs += @('--', '--demo', '--database', $database)
if ($ParolaDosyasi -and $mode -eq 'yeni') {
    $dotnetArgs += '--demo-parola-dosyasi'
}
& dotnet @dotnetArgs
exit $LASTEXITCODE
