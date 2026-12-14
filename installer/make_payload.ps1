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
# 编辑器 + 说明书
# 修改器没有 .exe.config：里面只有一句冗余的 supportedRuntime，构建时已关掉生成
# （见 trainer/BurgerShopTrainer.csproj 的 GenerateSupportedRuntime）。
# 【修改器本体不在这里】它进 trainer\，根目录只留一个入口，见下面那段。
# 【卸载脚本也不在这里】它的逻辑已经搬进 launcher —— 游戏目录里只该有 exe，
# 不该有让用户右键「使用 PowerShell 运行」的文件。
Copy-Item (Join-Path $build '使用说明.md')           $staging -Force
Copy-Item (Join-Path $build 'MANUAL.md')              $staging -Force

# 两个分层文件夹（放在游戏根目录）：
#   mods\     扩展 dll 的家 —— 由插件自己扫描加载，不进 BepInEx 的插件链
#   trainer\  金手指的地盘 —— 只改数值的那一侧
#
# 【每个目录必须至少有 README】Compress-Archive 不会打包空目录：
# 只建目录不塞文件，解压出来那个文件夹根本不存在。
# 文件名用 ASCII，避免中文名在 zip 条目里多一层编码不确定。
$modsDir    = Join-Path $staging 'mods'
$trainerDir = Join-Path $staging 'trainer'
New-Item -ItemType Directory -Path $modsDir    -Force | Out-Null
New-Item -ItemType Directory -Path $trainerDir -Force | Out-Null
Copy-Item (Join-Path $root 'mods-readme.txt')    (Join-Path $modsDir    'README.txt') -Force
Copy-Item (Join-Path $root 'trainer-readme.txt') (Join-Path $trainerDir 'README.txt') -Force

# 社区工具（安装器里勾选才会解出来，见 Installer.cs 里那段 startsWith 判断）：
#   tools\Tonic.exe     看已装的 mod
#   tools\Syrup.exe     mod 开发机
#   tools\Deployer.exe  重新部署一次（包内分发的那个 exe，这里也留一份）
#   tools\syrup-net\    Syrup 用的 C# 编译器（Roslyn 的 net472 版本，14 个文件）
#
# 【为什么这里是裸 exe，而 release 的 community-tools.zip 里是 .dat 段】
# 分段是为了「没跑过部署器的人手上没有能双击的东西」；安装器装完就是已部署状态，
# 再套一层分段只多一步。两边同一个版本号，exe 由同一次构建产出。
$toolsDir = Join-Path $staging 'tools'
New-Item -ItemType Directory -Path $toolsDir -Force | Out-Null
foreach ($t in @('Tonic.exe', 'Syrup.exe', 'Deployer.exe')) {
    $src = Join-Path $dist $t
    if (-not (Test-Path -LiteralPath $src)) { throw "找不到 dist\$t —— 先构建 tonic / syrup / deployer" }
    Copy-Item -LiteralPath $src (Join-Path $toolsDir $t) -Force
}

# 编译器。装 Syrup 却不给编译器，等于给了他一个编不出 dll 的开发机 ——
# 而那正是这个版本要解决的事，所以它跟 Syrup.exe 一起进，不做成单独选项。
# 材料在 refs\roslyn（取料脚本 tools\fetch-roslyn.ps1 负责准备，15 MB 不进仓库）。
$roslyn = Join-Path $build 'refs\roslyn'
if (-not (Test-Path -LiteralPath (Join-Path $roslyn 'csc.exe'))) {
    Write-Host '编译器还没取，先跑 tools/fetch-roslyn.ps1 ...'
    & pwsh -NoProfile -File (Join-Path $build 'tools\fetch-roslyn.ps1')
    if (-not (Test-Path -LiteralPath (Join-Path $roslyn 'csc.exe'))) {
        throw '取不到编译器 —— Syrup 会编不出 dll，先跑 tools/fetch-roslyn.ps1'
    }
}
$netDir = Join-Path $toolsDir 'syrup-net'
New-Item -ItemType Directory -Path $netDir -Force | Out-Null
# 逐个文件复制，不用 "*" 通配：-LiteralPath 不展开通配符，
# 而这里每一步都要能对着盘上的真实文件核 —— 少一个 csc.exe 就是装了个编不出东西的 Syrup。
foreach ($f in @(Get-ChildItem -LiteralPath $roslyn -File)) {
    Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $netDir $f.Name) -Force
}
$netFiles = @(Get-ChildItem -LiteralPath $netDir -File)
$netMb = [math]::Round(($netFiles | Measure-Object Length -Sum).Sum / 1MB, 2)
Write-Host "已并入编译器：tools\syrup-net\（$($netFiles.Count) 个文件，$netMb MB）"

# 根目录只留一个入口：
#   根\18-9L-6_ED-7-45-45_C-LS-Trainer.exe   ← launcher，沿用旧名字
#   trainer\18-9L-6_ED-7-45-45_C-LS-Trainer.exe  ← 修改器本体
#
# 沿用旧名字是有意的：改造之前用户建好的桌面快捷方式指向的就是这个路径，
# 现在同一个路径上是一个入口，双击照样打开修改器，快捷方式一个都不用重建。
# 两个文件在 dist 里名字不同（BurgerShopLauncher.exe / ..._Trainer.exe），
# 装进游戏目录后才会出现「同名不同位置」—— 那正是这个布局的意思。
$trainerExe = '18-9L-6_ED-7-45-45_C-LS-Trainer.exe'
Copy-Item -LiteralPath (Join-Path $dist $trainerExe)          (Join-Path $trainerDir $trainerExe) -Force
Copy-Item -LiteralPath (Join-Path $dist 'BurgerShopLauncher.exe') (Join-Path $staging $trainerExe)    -Force

# 曲子不在这里 —— 它是安装程序自己的背景音乐，作为独立的嵌入资源编进 exe
# （见 Installer.csproj 的 EmbeddedResource）。装完游戏目录里不会多出这个文件。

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
