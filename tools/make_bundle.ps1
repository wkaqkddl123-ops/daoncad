# DaonCAD bundle packager
param([switch]$Install, [string]$Edition = "Staff", [switch]$SkipBuild)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$bundle = Join-Path $root "dist\DaonCAD.bundle"

if (!$SkipBuild) {
    dotnet build (Join-Path $root "DaonCad.sln") -c Release -m:1 --no-restore --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Build Failed" }
}

if (Test-Path $bundle) { Remove-Item $bundle -Recurse -Force }
New-Item -ItemType Directory -Force $bundle | Out-Null
Copy-Item (Join-Path $root "bundle\PackageContents.xml") $bundle

$targets = @{ "R24" = "net48"; "R25" = "net8.0-windows"; "R26" = "net10.0-windows" }
foreach ($series in $targets.Keys) {
    $dest = Join-Path $bundle "Contents\$series"
    New-Item -ItemType Directory -Force $dest | Out-Null
    Get-ChildItem (Join-Path $root "src\*\bin\Release\$($targets[$series])\DaonCad*.dll") |
        Copy-Item -Destination $dest -Force

    # 오픈소스 의존 DLL (DaonCad.Core 가 사용: Clipper2 / NetTopologySuite / ACadSharp)
    # NuGet 캐시에서 해당 TFM 에 맞는 어셈블리를 직접 복사한다. 누락 시 AutoCAD 로드 시 FileNotFound 로 실패한다.
    $nuget = Join-Path $env:USERPROFILE ".nuget\packages"
    $deps = @{
        "R24" = @(
            (Join-Path $nuget "clipper2\2.0.0\lib\netstandard2.0\Clipper2Lib.dll"),
            (Join-Path $nuget "nettopologysuite\2.6.0\lib\netstandard2.0\NetTopologySuite.dll"),
            (Join-Path $nuget "acadsharp\3.8.35\lib\net48\ACadSharp.dll")
        )
        "R25" = @(
            (Join-Path $nuget "clipper2\2.0.0\lib\netstandard2.0\Clipper2Lib.dll"),
            (Join-Path $nuget "nettopologysuite\2.6.0\lib\netstandard2.1\NetTopologySuite.dll"),
            (Join-Path $nuget "acadsharp\3.8.35\lib\net8.0\ACadSharp.dll")
        )
        "R26" = @(
            (Join-Path $nuget "clipper2\2.0.0\lib\netstandard2.0\Clipper2Lib.dll"),
            (Join-Path $nuget "nettopologysuite\2.6.0\lib\netstandard2.1\NetTopologySuite.dll"),
            (Join-Path $nuget "acadsharp\3.8.35\lib\net10.0\ACadSharp.dll")
        )
    }
    foreach ($dep in $deps[$series]) {
        if (-not (Test-Path $dep)) { throw "필수 오픈소스 의존 DLL 없음: $dep" }
        Copy-Item $dep -Destination $dest -Force
    }
    # .NET Framework 계열 부가 의존성(System.Memory 등)은 Core 출력에서 함께 복사
    $coreBin = Join-Path $root "src\DaonCad.Core\bin\Release\$($targets[$series])"
    Get-ChildItem (Join-Path $coreBin "System.*.dll") -ErrorAction SilentlyContinue |
        Copy-Item -Destination $dest -Force

    $cfgContent = "# DaonCAD Edition Config`r`nEdition=" + $Edition
    [System.IO.File]::WriteAllText((Join-Path $dest "edition.config"), $cfgContent)
}

# 매니페스트 검사: AutoCAD 자동 로드가 실패하지 않도록 BOM 금지 + 등록한 모든 모듈 파일 존재 확인.
# (2026-11-16: 없는 DaonCad.Earth.dll 등록·BOM 때문에 v0.27.1~v0.28.4 번들이 자동 로드되지 않은 사고 재발 방지)
$manifestPath = Join-Path $bundle "PackageContents.xml"
$manifestBytes = [System.IO.File]::ReadAllBytes($manifestPath)
if ($manifestBytes.Length -ge 3 -and $manifestBytes[0] -eq 0xEF -and $manifestBytes[1] -eq 0xBB -and $manifestBytes[2] -eq 0xBF) {
    throw "PackageContents.xml 에 UTF-8 BOM 이 있습니다. BOM 없이 저장하세요: $manifestPath"
}
$missingModules = @()
foreach ($entry in ([xml][System.Text.Encoding]::UTF8.GetString($manifestBytes)).ApplicationPackage.Components.ComponentEntry) {
    $modulePath = Join-Path $bundle ($entry.ModuleName -replace '^\./', '')
    if (!(Test-Path -LiteralPath $modulePath -PathType Leaf)) { $missingModules += $entry.ModuleName }
}
if ($missingModules) {
    throw "PackageContents.xml 에 등록됐지만 번들에 없는 모듈: " + (($missingModules | Sort-Object -Unique) -join ", ")
}

# Autodesk API/SDK DLL은 AutoCAD 설치본에서 로드한다. 재배포 금지 파일이 번들에 섞이면 배포를 중단한다.
$forbiddenAutodeskDlls = @("acmgd.dll", "acdbmgd.dll", "accoremgd.dll")
$includedAutodeskDlls = Get-ChildItem $bundle -Recurse -File | Where-Object {
    $forbiddenAutodeskDlls -contains $_.Name.ToLowerInvariant()
}
if ($includedAutodeskDlls) {
    $paths = ($includedAutodeskDlls | ForEach-Object { $_.FullName }) -join "; "
    throw "Autodesk API DLL이 번들에 포함되어 패키징을 중단합니다: $paths"
}

Write-Host "Bundle Created: $bundle (Edition: $Edition)"
Get-ChildItem $bundle -Recurse -File | ForEach-Object { "  " + $_.FullName.Substring($bundle.Length + 1) }

if ($Install) {
    $plugins = Join-Path $env:APPDATA "Autodesk\ApplicationPlugins"
    New-Item -ItemType Directory -Force $plugins | Out-Null
    $target = Join-Path $plugins "DaonCAD.bundle"
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    Copy-Item $bundle $target -Recurse
    Write-Host "Installed successfully: $target"
}
