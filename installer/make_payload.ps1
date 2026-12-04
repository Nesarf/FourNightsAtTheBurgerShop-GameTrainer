# 组装安装程序的载荷（BepInEx 核心 + 插件 + 编辑器 + 卸载脚本）
# 产出：installer\payload.zip（内嵌进安装程序 exe 的资源）

$ErrorActionPreference = 'Stop'

$root      = Split-Path -Parent $MyInvocation.MyCommand.Path
$build     = Split-Path -Parent $root
$dist      = Join-Path $build 'dist'
# 游戏目录从 tools/gamepath.txt 读 —— 那个文件本来就有，而且在 gitignore 里。
# 写死在脚本里的话：发布副本带本机路径、换成占位符又跑不了。
$repoRoot = Split-Path -Parent $PSScriptRoot
$gamePathFile = Join-Path $repoRoot 'tools\gamepath.txt'
if (-not (Test-Path $gamePathFile)) { throw '找不到 tools/gamepath.txt —— 先写一行游戏目录进去' }
$game = (Get-Content $gamePathFile -Raw).Trim()
# 【磁盘守护】临时文件不放 C 盘。$env:TEMP 在 C:\Users\...\Temp，
# 政策明令禁止。默认用仓库内的 _tmp（机器无关），也可用环境变量覆盖。
$cacheTmp = if ($env:DSH_CACHE_TMP) { $env:DSH_CACHE_TMP } else { Join-Path $build '_tmp' }
New-Item -ItemType Directory -Force -Path $cacheTmp | Out-Null
$bepSrc    = Join-Path $cacheTmp 'BepInEx_clean'

# 1) 从官方压缩包重新解出干净的 BepInEx（不用游戏目录里那份，避免带入运行缓存）
$zip = Join-Path $cacheTmp 'BepInEx_win_x64.zip'
if (-not (Test-Path $zip)) {
    Write-Host '下载 BepInEx 5.4.23.5 ...'
    Invoke-WebRequest -Uri 'https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.5/BepInEx_win_x64_5.4.23.5.zip' -OutFile $zip
}

if (Test-Path $bepSrc) { Remove-Item $bepSrc -Recurse -Force }
New-Item -ItemType Directory -Path $bepSrc -Force | Out-Null
Expand-Archive -Path $zip -DestinationPath $bepSrc -Force
Remove-Item (Join-Path $bepSrc 'changelog.txt') -Force -ErrorAction SilentlyContinue

# 2) 插件与配置
$plugDir = Join-Path $bepSrc 'BepInEx\plugins'
$cfgDir  = Join-Path $bepSrc 'BepInEx\config'
New-Item -ItemType Directory -Path $plugDir -Force | Out-Null
New-Item -ItemType Directory -Path $cfgDir  -Force | Out-Null

# 插件文件名含数学乘号与方括号，用 [char] 构造，不依赖脚本编码；
# 拷贝必须 -LiteralPath，否则 [ED] / [C] 会被当成通配字符类
$plugName = '2' + [char]0x00D7 + '9+9L+6[ED]+7+2' + [char]0x00D7 + '45' + [char]0x2192 + '1[C]+LS.dll'
Copy-Item -LiteralPath (Join-Path $dist $plugName) -Destination $plugDir -Force

# 配置：打的是仓库里那一份，不是这台机器上的那一份。
#
# 【这里改过两次，第二次才对】
# 原来的写法是 Copy-Item $game\BepInEx\config\nesarf.burgershop.modder.cfg ——
# 把打包机当前的配置复制进载荷。那份会随调试漂移，谁也说不清用户装到的是什么。
# issue #4 报的就是这个现象。
#
# 我随后改成「完全不打包」—— 那也错了：这份配置是作者点名要给用户的起点，
# 一整套调好的手感参数（TargetHp 300、DemandThresholdBase_Osiri 100、CapStepPerSec 54.69…），
# 和代码默认值差着 114 项。不打包等于把这份工作丢掉。
#
# 正确做法：把它放进仓库，打包时取这一份。进 git、可审查、和打包机上怎么调试无关。
$shipCfg = Join-Path $root 'ship-default.cfg'
if (-not (Test-Path $shipCfg)) { throw '找不到 installer\ship-default.cfg —— 出厂配置必须留在仓库里' }
# 两份，内容相同：
#   .cfg         装完即可被编辑器读取的活跃配置
#   .shipped.cfg 出厂状态的参照，default 预设读它 —— 用户改过之后还能回到这里
Copy-Item $shipCfg (Join-Path $cfgDir 'nesarf.burgershop.modder.cfg')          -Force
Copy-Item $shipCfg (Join-Path $cfgDir 'nesarf.burgershop.modder.shipped.cfg')  -Force
Write-Host '已并入出厂配置：installer\ship-default.cfg（仓库内那份，不是本机当前的）'

# 3) 打包
$staging = Join-Path $root '_staging'
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
New-Item -ItemType Directory -Path $staging -Force | Out-Null

# BepInEx 整棵（core/plugins/config）
Copy-Item (Join-Path $bepSrc 'BepInEx') $staging -Recurse -Force
# doorstop 三件套
Copy-Item (Join-Path $bepSrc 'winhttp.dll')          $staging -Force
Copy-Item (Join-Path $bepSrc 'doorstop_config.ini')  $staging -Force
Copy-Item (Join-Path $bepSrc '.doorstop_version')    $staging -Force -ErrorAction SilentlyContinue
# 编辑器 + 卸载脚本
Copy-Item (Join-Path $dist '数值修改器.exe')         $staging -Force
Copy-Item (Join-Path $dist '数值修改器.exe.config')  $staging -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $dist '卸载还原.ps1')           $staging -Force
Copy-Item (Join-Path $build '使用说明.md')           $staging -Force
Copy-Item (Join-Path $build 'MANUAL.md')              $staging -Force

# 随包曲子：安装到游戏根目录，文件名 RaveForever.ogg。
# 源文件在 installer\assets\ 下，那个目录被 .gitignore 挡住 —— 34 MB 的 ogg 一旦提交就永远
# 留在 git 历史里，而 git 对它没有压缩余地。代价是换台机器构建时它可能不在，
# 所以这里明说，不安静地少一个文件。
$rave = Join-Path $root 'assets\RaveForever.ogg'
if (Test-Path $rave) {
    Copy-Item $rave $staging -Force
    Write-Host ('已并入随包曲子：RaveForever.ogg（{0:N1} MB）' -f ((Get-Item $rave).Length / 1MB))
} else {
    Write-Warning '未找到 installer\assets\RaveForever.ogg —— 这一版安装包不含随包曲子'
}

$payload = Join-Path $root 'payload.zip'
if (Test-Path $payload) { Remove-Item $payload -Force }
Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $payload -CompressionLevel Optimal

Remove-Item $staging -Recurse -Force

$mb = [math]::Round((Get-Item $payload).Length / 1MB, 2)
Write-Host "载荷已生成：$payload  ($mb MB)" -ForegroundColor Green

# 列出内容概览
Add-Type -AssemblyName System.IO.Compression.FileSystem
$z = [System.IO.Compression.ZipFile]::OpenRead($payload)
$n = $z.Entries.Count
$top = $z.Entries | ForEach-Object { ($_.FullName -split '/')[0] } | Sort-Object -Unique
$z.Dispose()
Write-Host "共 $n 个条目，顶层：$($top -join ', ')"
