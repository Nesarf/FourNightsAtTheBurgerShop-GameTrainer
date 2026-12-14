# fetch-roslyn.ps1 — 取一份能在 .NET Framework 上跑的 C# 编译器
#
# Syrup 要能编出真 dll，而玩家不该为这件事装 .NET SDK。可行的材料有两种：
#
#   1) 系统自带的 csc.exe（%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\）
#      —— 不用取，但它是 Roslyn 之前那一代，只到 C# 5：没有字符串插值、
#         没有 ?.、没有 nameof、没有表达式体。够写插件，但不像这个年代的东西。
#   2) Microsoft.Net.Compilers.Toolset 的 net472 那一份
#      —— 真 Roslyn，C# 最新语法，约 24 MB。Syrup 默认用它。
#
# 这份脚本只做第 2 件事的另一半：把材料取回来并削到最小。削什么有依据 ——
# 我们直接调 csc.exe，不走 MSBuild，所以 csi / vbc / VBCSCompiler / 脚本程序集 /
# MSBuild 任务与 .targets 全都用不上；只编 C#，所以 VisualBasic 那一份不要；
# 只跑 64 位，所以 DiaSymReader 的 arm64 与 x86 也不要。
#
# 删完仍要能独立跑起来，这一点是实测过的：把留下来的 14 个文件单独放进一个空目录，
# csc.exe 编出了一个用了字符串插值、?.、nameof、元组的插件。它不依赖 tasks\net472
# 这个目录形状，也不依赖 MSBuild。
#
# 用法：pwsh tools/fetch-roslyn.ps1
# 落点：refs\roslyn\（refs/ 已在 .gitignore 里 —— 15 MB 二进制不进仓库）

param(
    [string]$Version = '4.14.0',
    [string]$Out = ''
)

$ErrorActionPreference = 'Stop'

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo     = Split-Path -Parent $toolsDir
if ([string]::IsNullOrEmpty($Out)) { $Out = Join-Path $repo 'refs\roslyn' }

# 这 14 个是 csc.exe 单独跑起来真正要的全部。
$keepNames = @(
    'csc.exe',
    'csc.exe.config',
    'csc.rsp',
    'Microsoft.CodeAnalysis.CSharp.dll',
    'Microsoft.CodeAnalysis.dll',
    'Microsoft.DiaSymReader.Native.amd64.dll',
    'System.Collections.Immutable.dll',
    'System.Reflection.Metadata.dll',
    'System.Memory.dll',
    'System.Buffers.dll',
    'System.Numerics.Vectors.dll',
    'System.Runtime.CompilerServices.Unsafe.dll',
    'System.Threading.Tasks.Extensions.dll',
    'System.Text.Encoding.CodePages.dll'
)

# 已经取过就不重取 —— 这个脚本会被反复调用，而 24 MB 每次重下一遍没有意义。
$csc = Join-Path $Out 'csc.exe'
if (Test-Path -LiteralPath $csc) {
    $have = @(Get-ChildItem -LiteralPath $Out -File).Count
    $mb = [math]::Round(((Get-ChildItem -LiteralPath $Out -File | Measure-Object Length -Sum).Sum) / 1MB, 2)
    if ($have -eq $keepNames.Count) {
        "已经取好了：$Out（$have 个文件，$mb MB），跳过。"
        return
    }
    "目录里已有内容但不完整（$have / $($keepNames.Count)），重新取。"
    Remove-Item -LiteralPath $Out -Recurse -Force
}

$work = Join-Path $repo 'refs\.roslyn-cache'
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Path $work -Force | Out-Null

# 用 dotnet 去取包：Invoke-WebRequest 到 nuget.org 在这台机器上会 SSL 握手失败，
# 而 dotnet 自己的通道是通的。restore 一个只引这一个包的临时工程即可。
$proj = Join-Path $work 'probe'
New-Item -ItemType Directory -Path $proj -Force | Out-Null
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net472</TargetFramework>
    <OutputType>Library</OutputType>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Net.Compilers.Toolset" Version="$Version" />
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath (Join-Path $proj 'probe.csproj') -Encoding utf8

$pkgCache = Join-Path $work 'pkgs'
$env:NUGET_PACKAGES = $pkgCache
"取 Microsoft.Net.Compilers.Toolset $Version ..."
$null = dotnet restore $proj --nologo 2>&1

$src = Join-Path $pkgCache "microsoft.net.compilers.toolset\$Version\tasks\net472"
if (-not (Test-Path -LiteralPath $src)) {
    throw "没取到 $src —— 检查网络，或者换一个版本号"
}

$before = (Get-ChildItem -LiteralPath $src -File | Measure-Object Length -Sum).Sum
New-Item -ItemType Directory -Path $Out -Force | Out-Null

$missing = @()
foreach ($n in $keepNames) {
    $from = Join-Path $src $n
    if (Test-Path -LiteralPath $from) {
        Copy-Item -LiteralPath $from -Destination (Join-Path $Out $n) -Force
    } else {
        $missing += $n
    }
}
if ($missing.Count -gt 0) {
    throw "包里缺这些文件：$($missing -join ', ') —— 版本可能变了，先核一遍 keepNames"
}

$after = (Get-ChildItem -LiteralPath $Out -File | Measure-Object Length -Sum).Sum
Remove-Item $work -Recurse -Force

''
"取好了：$Out"
"  $($keepNames.Count) 个文件，$([math]::Round($after / 1MB, 2)) MB"
"  （原包 net472 那一份是 $([math]::Round($before / 1MB, 2)) MB，削掉了 $([math]::Round(($before - $after) / 1MB, 2)) MB）"
''
Get-ChildItem -LiteralPath $Out -File | Sort-Object Length -Descending |
    ForEach-Object { "  {0,-52} {1,8} KB" -f $_.Name, [math]::Round($_.Length / 1KB) }
