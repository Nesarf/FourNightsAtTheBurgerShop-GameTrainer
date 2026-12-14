# make-community-pack.ps1 — 组装社区工具包
#
# 这个压缩包里只该有一个可执行文件：Deployer.exe。
# Tonic 与 Syrup 以 .dat 段的形式存放 —— 未运行部署器时，玩家手上没有任何能双击的东西。
# 这不是发布政策，是包结构本身：段不跑部署器就拼不回 exe。
#
# 出包同时自检三件事，因为它们任何一条失效都不会在别处报错：
#   1) 包里只有一个 exe
#   2) 两个程序的段都在，且拼回来与 dist 里的原件逐字节相同
#   3) 包里没有裸的 Tonic.exe / Syrup.exe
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

    "  $stem：$($parts.Count) 段，往返一致（$($rebuilt.Length) 字节）"
}

# 自检 2：段能拼回原样
'自检：数据段能否拼回原样'
Assert-Roundtrip 'tonic' $tonic
Assert-Roundtrip 'syrup' $syrup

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
Get-ChildItem $Out | Select-Object Name, Length | Format-Table -AutoSize
