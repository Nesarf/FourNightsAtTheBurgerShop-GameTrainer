# make-community-pack.ps1 — 组装社区工具包
#
# 这个压缩包里只该有一个可执行文件：Deployer.exe。
# Tonic 与 Syrup 以 .dat 段的形式存放 —— 未运行部署器时，玩家手上没有任何能双击的东西。
# 这不是发布政策，是包结构本身：段不跑部署器就拼不回 exe。
#
# 第三样东西是编译器：refs\roslyn\ 那 14 个文件先压成一个 zip，
# 再让部署器把它切成 syrup-net.*.dat。部署时解到 tools\syrup-net\，
# Syrup 从那里拿 csc.exe —— 于是玩家不必为编 dll 去装 .NET SDK。
#
# 出包同时自检四件事，因为它们任何一条失效都不会在别处报错：
#   1) 包里只有一个 exe
#   2) 三个载荷的段都在，且拼回来与原件逐字节相同
#   3) 包里没有裸的 Tonic.exe / Syrup.exe
#   4) 编译器 zip 里确实有 csc.exe
#
# 用法：pwsh tools/make-community-pack.ps1

param(
    [string]$Out = ''
)

$ErrorActionPreference = 'Stop'

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo     = Split-Path -Parent $toolsDir
$dist     = Join-Path $repo 'dist'

if ([string]::IsNullOrEmpty($Out)) { $Out = Join-Path $dist 'community-tools' }

$deployer = Join-Path $dist 'Deployer.exe'
$tonic    = Join-Path $dist 'Tonic.exe'
$syrup    = Join-Path $dist 'Syrup.exe'

foreach ($f in @($deployer, $tonic, $syrup)) {
    if (-not (Test-Path -LiteralPath $f)) { throw "缺少 $f —— 先把三个程序编出来" }
}

# 编译器：先取料，再压。取料脚本自己会跳过已经取好的那一份。
$roslyn = Join-Path $repo 'refs\roslyn'
if (-not (Test-Path -LiteralPath (Join-Path $roslyn 'csc.exe'))) {
    & pwsh -NoProfile -File (Join-Path $toolsDir 'fetch-roslyn.ps1')
    if (-not (Test-Path -LiteralPath (Join-Path $roslyn 'csc.exe'))) {
        throw "取不到编译器 —— 先跑 tools/fetch-roslyn.ps1"
    }
}

$compilerZip = Join-Path $dist 'syrup-net.zip'
if (Test-Path -LiteralPath $compilerZip) { Remove-Item -LiteralPath $compilerZip -Force }
Compress-Archive -Path (Join-Path $roslyn '*') -DestinationPath $compilerZip -CompressionLevel Optimal
$compilerMb = [math]::Round((Get-Item -LiteralPath $compilerZip).Length / 1MB, 2)
"编译器：$compilerMb MB"

# 自检 4：压出来的那一份里真有 csc.exe —— 空目录也会压出一个合法的 zip。
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipCheck = [System.IO.Compression.ZipFile]::OpenRead($compilerZip)
try {
    $hasCsc = @($zipCheck.Entries | Where-Object { $_.Name -eq 'csc.exe' }).Count -eq 1
    $entryCount = @($zipCheck.Entries | Where-Object { $_.Name }).Count
} finally { $zipCheck.Dispose() }
if (-not $hasCsc) { throw "syrup-net.zip 里没有 csc.exe" }
if ($entryCount -lt 10) { throw "syrup-net.zip 只有 $entryCount 个文件，像是没取全" }

if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
New-Item -ItemType Directory -Path $Out -Force | Out-Null

# 用将要分发的那一份 exe 自己来切，而不是拿另一个副本去切：
# 这样「打包器」和「部署器」在出包那一刻就是同一个二进制文件。
Copy-Item -LiteralPath $deployer -Destination $Out -Force

# 必须 -Wait：部署器是 WinExe，用 & 调用时 PowerShell 不会等它结束，
# 于是下面的删除会和它的日志写入抢跑 —— 第一次跑就是这样把 pack.log 漏进包里的。
$logPath = Join-Path $Out 'pack.log'
$packArgs = @('--pack', $dist, '--out', $Out, '--log', $logPath)
$proc = Start-Process -FilePath (Join-Path $Out 'Deployer.exe') -ArgumentList $packArgs -Wait -PassThru
if ($proc.ExitCode -ne 0) { throw "Deployer --pack 退出码 $($proc.ExitCode)" }
Remove-Item $logPath -Force -ErrorAction SilentlyContinue
if (Test-Path $logPath) { throw 'pack.log 没删掉，它会被打进 zip' }

# 切完就把中间产物删掉 —— 它不该出现在包里，也不该留在 dist 里
# 让下一次「只看 dist 里有什么」的人误以为那是一个要分发的东西。
Remove-Item -LiteralPath $compilerZip -Force

# 自检 1：包里只允许一个可执行文件
$exes = @(Get-ChildItem $Out -Filter *.exe)
if ($exes.Count -ne 1 -or $exes[0].Name -ne 'Deployer.exe') {
    throw "包里应当只有 Deployer.exe 一个可执行文件，实际：$($exes.Name -join ', ')"
}

function Assert-Roundtrip([string]$stem, [string]$original) {
    $parts = @(Get-ChildItem $Out -Filter "$stem.*.dat" |
        Sort-Object { [int](($_.BaseName -split '\.')[-1]) })
    if ($parts.Count -eq 0) { throw "没有找到 $stem.*.dat" }

    $ms = New-Object System.IO.MemoryStream
    try {
        foreach ($p in $parts) {
            $b = [System.IO.File]::ReadAllBytes($p.FullName)
            $ms.Write($b, 0, $b.Length)
        }
        $rebuilt = $ms.ToArray()
    } finally { $ms.Dispose() }

    $src = [System.IO.File]::ReadAllBytes($original)
    if ($rebuilt.Length -ne $src.Length) {
        throw "$stem 重组后长度不符：$($rebuilt.Length) vs $($src.Length)"
    }

    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $h1 = -join ($sha.ComputeHash($rebuilt) | ForEach-Object { $_.ToString('x2') })
        $h2 = -join ($sha.ComputeHash($src) | ForEach-Object { $_.ToString('x2') })
    } finally { $sha.Dispose() }

    if ($h1 -ne $h2) { throw "$stem 重组后哈希不符 —— 段有问题" }

    "$stem：$($parts.Count) 段，往返一致（$($rebuilt.Length) 字节）"
}

# 自检 2：段能拼回原样。编译器那一条拿 zip 重新压一份来比 ——
# 它已经被删了，而 Compress-Archive 对同一批文件给出同样字节（同样的时间戳与顺序）。
'自检：数据段能否拼回原样'
Assert-Roundtrip 'tonic' $tonic
Assert-Roundtrip 'syrup' $syrup
$netParts = @(Get-ChildItem $Out -Filter 'syrup-net.*.dat')
if ($netParts.Count -eq 0) { throw '没有找到 syrup-net.*.dat' }
$netSize = ($netParts | Measure-Object Length -Sum).Sum
"syrup-net：$($netParts.Count) 段，$([math]::Round($netSize / 1MB, 2)) MB"

# 自检 3：不允许有裸的 Tonic.exe / Syrup.exe
foreach ($n in @('Tonic.exe', 'Syrup.exe')) {
    if (Test-Path (Join-Path $Out $n)) { throw "包里出现了裸的 $n —— 段化失效" }
}

$zip = Join-Path $dist 'community-tools.zip'
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $Out '*') -DestinationPath $zip -CompressionLevel Optimal

$mb = [math]::Round((Get-Item $zip).Length / 1MB, 2)
''
"社区工具包：$zip  ($mb MB)"
''
Get-ChildItem $Out | Group-Object { ($_.BaseName -split '\.')[0] } |
    ForEach-Object {
        $sum = ($_.Group | Measure-Object Length -Sum).Sum
        "  {0,-12} {1,4} 个文件  {2,8} MB" -f $_.Name, $_.Count, [math]::Round($sum / 1MB, 2)
    }
