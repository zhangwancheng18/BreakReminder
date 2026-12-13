param(
    [switch]$RunTests,
    [switch]$RegenIcon
)

$ErrorActionPreference = "Stop"

$root = $PSScriptRoot
$netDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$wpfDir = "$netDir\WPF"
$csc = "$netDir\csc.exe"

if (!(Test-Path $csc)) {
    throw "未找到 .NET Framework 4.x 编译器: $csc"
}

# 1. Generate app.ico
$icoPath = "$root\assets\app.ico"
if ($RegenIcon -or !(Test-Path $icoPath)) {
    & "$root\generate_icon.ps1" -OutPath $icoPath
}

# 2. Prepare dist directory
$distDir = "$root\dist"
if (!(Test-Path $distDir)) {
    New-Item -ItemType Directory -Path $distDir -Force | Out-Null
}
$outExe = "$distDir\BreakReminder.exe"

# 3. Collect all C# sources
$sources = Get-ChildItem -Path "$root\src" -Filter "*.cs" -Recurse | ForEach-Object { $_.FullName }
$webHtml = "$root\frontend\index.html"

$argsList = @(
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/utf8output",
    "/codepage:65001",
    "/win32manifest:$root\app.manifest",
    "/win32icon:$icoPath",
    "/resource:$webHtml,BreakReminder.frontend.index.html",
    "/out:$outExe",
    "/r:$wpfDir\PresentationFramework.dll",
    "/r:$wpfDir\PresentationCore.dll",
    "/r:$wpfDir\WindowsBase.dll",
    "/r:$netDir\System.Xaml.dll",
    "/r:$netDir\System.Windows.Forms.dll",
    "/r:$netDir\System.Drawing.dll",
    "/r:$netDir\System.Runtime.Serialization.dll",
    "/r:$netDir\System.Web.Extensions.dll",
    "/r:$netDir\System.Xml.dll"
) + $sources

Write-Host "正在编译 BreakReminder.exe (含内嵌网页控制台) ..." -ForegroundColor Cyan
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出码: $LASTEXITCODE"
}

$fi = Get-Item $outExe
Write-Host ("编译成功: {0} ({1:N1} KB)" -f $fi.FullName, ($fi.Length / 1024.0)) -ForegroundColor Green

# Copy web shortcut into dist as well
Copy-Item "$root\open_web_console.url" "$distDir\open_web_console.url" -Force -ErrorAction SilentlyContinue

if ($RunTests) {
    Write-Host "`n正在编译并运行单元测试..." -ForegroundColor Cyan
    $testExe = "$distDir\EngineTests.exe"
    $testSources = @(
        "$root\src\Models\AppSettings.cs",
        "$root\src\Models\DailyStats.cs",
        "$root\src\Services\NativeInterop.cs",
        "$root\src\Services\BreakEngine.cs",
        "$root\src\Services\TipsProvider.cs",
        "$root\tests\EngineTests.cs"
    )
    $testArgs = @(
        "/nologo",
        "/target:exe",
        "/optimize+",
        "/utf8output",
        "/codepage:65001",
        "/out:$testExe",
        "/r:$netDir\System.Runtime.Serialization.dll",
        "/r:$netDir\System.Xml.dll"
    ) + $testSources

    & $csc @testArgs
    if ($LASTEXITCODE -ne 0) {
        throw "测试编译失败"
    }

    & $testExe
    $testExit = $LASTEXITCODE
    Remove-Item $testExe -ErrorAction SilentlyContinue
    if ($testExit -ne 0) {
        throw "单元测试失败，退出码: $testExit"
    }
}
