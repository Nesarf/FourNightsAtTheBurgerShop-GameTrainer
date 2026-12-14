# 组装安装程序的载荷。
#
# 【它现在只做两件事】把材料准备齐（BepInEx 官方包解出来、编译器取回来），
# 然后调 Deployer 按 installer\payload.manifest 组装。
#
# 【为什么组装搬进了程序】载荷里「有什么、从哪来、放到哪」是内容；写成 ps1 的话，
# 每次想知道「这一版装进去的是什么」都得读一遍过程代码。现在它是一份可以逐行核对的
# 清单，执行器是 Deployer 的 --payload —— 和部署器共用同一个程序，与社区包那条路一样。
#
# 【为什么下载留在这里】取料要联网，而分发给玩家的程序不该带着下载能力。

$ErrorActionPreference = 'Stop'

$root  = Split-Path -Parent $MyInvocation.MyCommand.Path     # installer\
$build = Split-Path -Parent $root                            # 仓库根
$dist  = Join-Path $build 'dist'
$cacheTmp = if ($env:DSH_CACHE_TMP) { $env:DSH_CACHE_TMP } else { Join-Path $build '_tmp' }
New-Item -ItemType Directory -Force -Path $cacheTmp | Out-Null

# 1) BepInEx：官方压缩包解出来的干净副本（不用游戏目录里那份，免得带进运行缓存）
$bepSrc = Join-Path $cacheTmp 'BepInEx_clean'
$zip    = Join-Path $cacheTmp 'BepInEx_win_x64.zip'
if (-not (Test-Path (Join-Path $bepSrc 'winhttp.dll'))) {
    if (-not (Test-Path $zip)) {
        Write-Host '下载 BepInEx 5.4.23.5 ...'
        Invoke-WebRequest -Uri 'https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.5/BepInEx_win_x64_5.4.23.5.zip' -OutFile $zip
    }
    if (Test-Path $bepSrc) { Remove-Item $bepSrc -Recurse -Force }
    New-Item -ItemType Directory -Path $bepSrc -Force | Out-Null
    Expand-Archive -Path $zip -DestinationPath $bepSrc -Force
}

# 2) 编译器：装 Syrup 却不给编译器，等于给了他一个编不出 dll 的开发机
$roslyn = Join-Path $build 'refs\roslyn'
if (-not (Test-Path (Join-Path $roslyn 'csc.exe'))) {
    Write-Host '编译器还没取，先跑 tools/fetch-roslyn.ps1 ...'
    & pwsh -NoProfile -File (Join-Path $build 'tools\fetch-roslyn.ps1')
    if (-not (Test-Path (Join-Path $roslyn 'csc.exe'))) {
        throw '取不到编译器 —— Syrup 会编不出 dll，先跑 tools/fetch-roslyn.ps1'
    }
}

# 3) 交给部署器按清单组装
$deployer = Join-Path $dist 'Deployer.exe'
if (-not (Test-Path $deployer)) { throw '找不到 dist\Deployer.exe —— 先构建 deployer' }

$payload  = Join-Path $root 'payload.zip'
$log      = Join-Path $cacheTmp 'payload.log'
$manifest = Join-Path $root 'payload.manifest'

$p = Start-Process -FilePath $deployer -Wait -PassThru -NoNewWindow -ArgumentList @(
    '--payload', "`"$manifest`"",
    '--out',     "`"$payload`"",
    '--dist',    "`"$dist`"",
    '--refs',    "`"$(Join-Path $build 'refs')`"",
    '--bepinex', "`"$bepSrc`"",
    '--repo',    "`"$build`"",
    '--log',     "`"$log`""
)

$logText = if (Test-Path $log) { Get-Content $log -Raw } else { '' }
if (Test-Path $log) { Get-Content $log }
if ($p.ExitCode -ne 0 -or -not (Test-Path $payload) -or $logText -notmatch '载荷已生成') {
    throw "载荷没生成：`n$logText"
}

# 4) 列一下内容概览
Add-Type -AssemblyName System.IO.Compression.FileSystem
$z = [System.IO.Compression.ZipFile]::OpenRead($payload)
$n = $z.Entries.Count
$top = $z.Entries | ForEach-Object { ($_.FullName -split '/')[0] } | Sort-Object -Unique
$z.Dispose()
$mb = [math]::Round((Get-Item $payload).Length / 1MB, 2)
Write-Host "载荷已生成：$payload  ($mb MB)"
Write-Host "共 $n 个条目，顶层：$($top -join ', ')"
