> ## 警告：本仓库面向成人内容
>
> **这是一个 18+ 仓库。**
>
> 它针对的游戏《Four Nights at the Burger Shop》是一款成人向作品，
> 说明书与变更记录里会提到该游戏的成人内容（但不含任何图片、模型或程序集）。
>
> **未满 18 岁请不要继续。** 如果你对成人内容不适，请离开此页面。
>
> 本仓库**不包含**游戏的任何素材 —— 没有贴图、没有模型、没有程序集。
> 只有修改器的源码、说明书和编译产物。

---

**中文** | [**English**](README-eng.md)

---

# 汉堡店的四个夜晚（Four Nights at the Burger Shop）· 数值修改器

给《Four Nights at the Burger Shop ～ハンバーガー食べながら食べられるミニゲーム～》做的
**BepInEx 插件 + 配套修改器**。游戏本体不会被改动。

> **这个游戏在中文社区也写作「汉堡店的四个夜晚」。**
> 如果你搜的是「汉堡店的四个夜晚修改器」「Four Nights at the Burger Shop 修改器」
> 「汉堡店四个夜晚 数值修改器」「burger shop 修改器」—— 找的就是这里。
> 日文原名是《Four Nights at the Burger Shop ～ハンバーガー食べながら食べられるミニゲーム～》。

> **本仓库不包含游戏的任何素材或程序集。**
> 编译需要你**自己从游戏安装目录**取引用 DLL（见下方「编译」）。
> 这是有意为之 —— 游戏资源受版权保护，不应该被再分发。

---

## 运行环境

完整的依赖清单。**列出来的每一项都写了"谁来提供"** ——
标"系统自带"或"安装程序自带"的，你不需要做任何事。

### 一、修改器（三个程序）

| 依赖 | 谁来提供 | 通常是否已具备 |
| --- | --- | --- |
| Windows（x64 或 x86） | 你的机器 | 必需 |
| **.NET Framework 4.7.2** | 系统 | Win10 1809+ / Win11 自带；Win7 SP1 / 8.1 要装 |
| Windows Forms | .NET 的一部分 | 装好 .NET 就有 |
| `System.IO.Compression` | .NET 的一部分 | 同上（安装程序解压用） |

**.NET Framework 4.7.2 下载**（只有 Win7 / 8.1 需要）：
[离线安装包](https://dotnet.microsoft.com/download/dotnet-framework/net472)

### 二、插件（`2×9+9L+6[ED]+7+2×45→1[C]+LS.dll`）

> 这个文件名是**程序集名**，里面有数学乘号和方括号，所以看着像一道算式。
> 下载的 Release 资产叫 `18-9L-6_ED-7-45-45_C-LS.dll`（可读），装进 `BepInEx/plugins/` 之后是这个程序集名。
> **BepInEx 靠反射读插件特性来识别，文件名不影响加载。**

| 依赖 | 谁来提供 | 通常是否已具备 |
| --- | --- | --- |
| BepInEx 5.4.23.5 | **安装程序自带** | 不用管 |
| ├ `BepInEx/core/BepInEx.dll` 等 | 安装程序自带 | 不用管 |
| ├ `0Harmony.dll`（HarmonyX） | 安装程序自带 | 不用管 |
| ├ `Mono.Cecil.dll` | 安装程序自带 | 不用管 |
| ├ `MonoMod.*.dll` | 安装程序自带 | 不用管 |
| ├ `winhttp.dll`（Doorstop 注入器） | 安装程序自带 | 不用管 |
| └ `doorstop_config.ini` | 安装程序自带 | 不用管 |
| Unity 2022.1 的 Mono 运行时 | **游戏自带** `MonoBleedingEdge` | 不用管 |
| 游戏程序集（`Assembly-CSharp.dll` 等） | 游戏自带 | 不用管 |

> **只有手动安装**（自己把 `.dll` 放进 `BepInEx/plugins/`）才需要先有 BepInEx。
> 手动安装的话去 [BepInEx Releases](https://github.com/BepInEx/BepInEx/releases) 下
> **5.4.23.5 x64**（这个游戏的 Unity 是 64 位的）。

### 三、游戏本体

| 依赖 | 谁来提供 | 通常是否已具备 |
| --- | --- | --- |
| Windows | 你的机器 | 必需 |
| **显卡驱动** | 显卡厂商 | 需要自己保持较新 |
| `d3d11.dll` — Direct3D 11（主渲染器） | 系统 | Win10 / 11 自带 |
| `dxgi.dll` | 系统 | 自带 |
| `d3d9.dll` — Direct3D 9（回退） | 系统 | 自带 |
| `opengl32.dll` — OpenGL（回退） | 系统 | 自带 |
| `vulkan-1.dll` — Vulkan（可选） | 显卡驱动 | 装好驱动就有 |
| `d3dcompiler_47.dll` — 着色器编译 | 系统 | Win10 / 11 自带；**Win7 / 8 可能缺** |
| `xinput1_3.dll` — 手柄支持 | 系统 | Win10 自带；**Win7 / 8 可能缺** |
| `dsound.dll` — DirectSound | 系统 | 自带 |

**Win7 / 8 上如果缺 `d3dcompiler_47.dll` 或 `xinput1_3.dll`**，
装一次 [DirectX 终端运行时](https://www.microsoft.com/download/details.aspx?id=35) 即可
（包很小）。这两个都在里面。

> 顺带一提：`UnityPlayer.dll` 自己也引用 `winhttp.dll` ——
> 而 BepInEx 的 Doorstop 正是靠替换这个 DLL 来注入的。所以它是个很自然的注入点。

### 四、不需要装的东西

| 不需要 | 为什么 |
| --- | --- |
| BepInEx | 安装程序自带（内嵌在 exe 里） |
| .NET SDK / .NET 运行时（CoreCLR） | 用的是 .NET **Framework**，不是 .NET 5+ |
| **Visual C++ 运行库** | `UnityPlayer.dll` 不引用 `vcruntime140` / `msvcp140` |
| Mono | 游戏目录自带 `MonoBleedingEdge` |
| 管理员权限 | 装在自己的游戏目录里即可 |
| 联网 | 安装程序里的 BepInEx 是内嵌的，不会去下载 |
| Java / Python / Node 之类 | 与本项目无关 |

### 五、排查顺序

游戏跑不起来时，**按这个顺序查**，别一上来就怀疑修改器：

1. **不开修改器，直接启动游戏** —— 能进游戏吗？
2. 进不去 → 显卡驱动 / DirectX 运行时的问题，和修改器无关
3. 能进去但按 F9 没反应 → 才轮到查修改器（见下方「常见问题」）

---

## 支持的游戏版本

**这款游戏没有版本号。** exe 的 `FileVersion` 填的是 Unity 的版本，`app.info` 里只有厂商名和标题
（`幻夢劇場シャルロッテ | Four Nights at the Burger Shop`）。

所以下面给的是**可以自己核对的事实**，不是一句"支持 v1.0"。

### 开发与测试对着的这一份

| 项目 | 值 |
| --- | --- |
| **引擎** | Unity **2022.1.24f1** (`709dddfb713f`) |
| **游戏程序集** | `Four Nights at the Burger Shop_Data/Managed/Assembly-CSharp.dll` |

实测过的构建，一份一行：

| 构建 | 大小 | SHA256 |
| --- | --- | --- |
| 最初 | 293888 字节 | `9f2c64db2dc259d4347aeb00ef644507a22aee9d5a3b66328cb27babda9a0bb4` |
| Ver. 1.2 | 306176 字节 | `11bbe4e5027f8d6fcec8bf44b7b4f3448b31e9d2bc7bcd8f7a72f828bf8f18fc` |

这两份都实测过，补丁全挂上（43 个挂载点）。指纹不在表里也不一定坏 ——
这个游戏没有版本号，作者每次更新都会重新编译程序集；**看日志里的挂载结果**比看指纹可靠。

自己核对：

```powershell
Get-FileHash "<游戏目录>\Four Nights at the Burger Shop_Data\Managed\Assembly-CSharp.dll" -Algorithm SHA256
```

**对得上** → 和这个修改器开发时的是同一份，全部功能都是对着它验证的。

**对不上** → 不一定会坏，但**没验证过**。见下。

### 为什么用程序集指纹而不是版本号

这个修改器靠 Harmony 给游戏里的**具名方法**挂补丁：

```
TabemiControl.Osiri叩かれる / UpdateAtt / Osiri解除 / 頭叩かれるSit
Live2D_Animation_SitOsiri.Event_OsiriSyasei*
MenuControl.Timing / BuildMenu
```

**方法名或签名一变，对应的补丁就挂不上。** 版本号是发布者随便起的，程序集才是真正决定能不能挂的东西。

### 版本对不上会怎样

不会崩，也不会损坏存档。表现是**部分功能无效**：

- 插件启动时会在日志里报「找不到 xxx」或「挂载失败」
- 面板会显示「挂载点 36 个」这个数字 —— **少了就说明有补丁没挂上**
- 游戏里按 F9 还能打开面板，但对应那一栏的改动不生效

日志位置：`<游戏目录>/BepInEx/LogOutput.log`。
搜 `找不到` 或 `挂载` 就能看到哪些没成功。

### 插件会自己核对

不用手动比对。插件启动时会读一次游戏程序集，结论写在两处：

- **日志**：`<游戏目录>/BepInEx/LogOutput.log` 里搜「程序集核对」，
  会看到「与开发时一致」或「与开发时【不一致】」
- **面板**：「系统 → 取证 / 自检」的第一行就是它。不一致时会多出一个
  「看详情（程序集指纹）」按钮，点开能看到期望值与实际值

**只报告，不拦截** —— 版本不同不一定坏，硬拦会把「或许能用」变成「一定不能用」。

### 如果你的是别的版本

两个办法：

1. **告诉我**（仓库 Issue / bilibili / 邮箱都行）—— 如果能拿到那份程序集，
   把方法名和签名对一遍就能知道差在哪里
2. **自己看** —— 面板的「系统 → 取证 / 自检」里有绑定检查，会把没挂上的列出来

> 这个游戏有 DLC 和不同发布渠道的版本。**不同渠道的构建可能不一样**，
> 如果你是别的来源，先核对上面那个 SHA256 再装。

---

## 关于插件那个名字

装进 `BepInEx/plugins/` 之后的文件名不是英文词，是一串记号：

```
2×9+9L+6[ED]+7+2×45→1[C]+LS
```

它是 **Big Smoke 在 GTA San Andreas 里那次点单**的紧凑记法。原台词：

> I'll have two number 9s, a number 9 large, a number 6 with extra dip,
> a number 7, two number 45s, one with cheese, and a large soda.

逐项对应：

| 台词 | 记号 |
| --- | --- |
| two number 9s | `2` 乘 `9` |
| a number 9 large | `+ 9L` |
| a number 6 with extra dip | `+ 6[ED]`（ED = extra dip） |
| a number 7 | `+ 7` |
| two number 45s | `2` 乘 `45` |
| one with cheese | 箭头指向 `1[C]`（C = cheese） |
| and a large soda | `+ LS`（LS = large soda） |

译成中文就是：**两个 9 号、一个 9 号加大、一个 6 号加双份酱、一个 7 号、
两个 45 号其中一个加奶酪、一大杯汽水。**

为什么叫这个 —— 啊，就是个梗，没什么道理。

**不影响使用**：BepInEx 靠反射读插件特性来识别，文件名随便叫什么都行。
Release 上那两个可执行文件仍是 ASCII 名，因为资产名放不下这些字符。

---

## 里面有什么

| 目录 | 内容 |
| --- | --- |
| `plugin/` | BepInEx 插件源码（Harmony 补丁、游戏内命令通道、配置守卫、活动记录器） |
| `trainer/` | 配套修改器 `数值修改器.exe` 的源码（在游戏外改配置） |
| `tools/` | 社区工具：Tonic、Syrup、Deployer 与 Syrup 用的编译器 | 你自己双击 |
| `installer/` | 安装程序源码（把 BepInEx 与插件装进游戏目录，单文件分发） |
| `tonic/` | Tonic：mods 管理器（列包、启用禁用、排序、卸载） |
| `syrup/` | Syrup：mod 开发机（清单、验证、编译、导出） |
| `deployer/` | 部署器：把 .dat 段重组回可运行的程序 |
| `launcher/` | 游戏根目录那个入口 exe |
| `shared/` | 上面几个程序共用的清单读取与判据 |
| `tools/` | 调试用脚本（驱动游戏、快照配置、逻辑交叉检查） |
| `dist/` | 编译好的成品 |
| `使用说明.md` / `MANUAL.md` | **完整说明书**（功能、参数、排查），中 / 英 |
| `已知问题.md` / `KNOWN-ISSUES.md` | **当前未解决的问题**（只放还没修的），中 / 英 |
| `工程笔记.md` / `ENGINEERING-NOTES.md` | **工程笔记**：每个坑的症状 / 根因 / 修法 / 教训（45 条编号记录 + 5 篇附录 + 5 条 S 系列，带目录），中 / 英 |
| `更新日志.md` / `CHANGELOG.md` | 版本级变更，中 / 英 |

## 装好之后，游戏目录里多了什么

安装程序会在游戏根目录建两个文件夹，名字说明了各自的职责：

| 目录 | 放什么 | 谁管 |
| --- | --- | --- |
| `mods/` | 实现了 `IBurgerShopExtension` 的扩展 dll | 主插件在启动时扫描并加载 |
| `trainer/` | 只改数值的那一侧（目前只有一份说明） | 金手指 |

**`mods/` 不是 `BepInEx/plugins/`**，这一点值得单独说。BepInEx 只会从 `plugins/` 加载插件，
而且加载进来的东西彼此平级 —— 放那里的 dll 会和主插件抢同一批游戏方法，谁先谁后由 Harmony 的优先级决定。
`mods/` 里的 dll 不会被 BepInEx 启动，只由主插件用反射找出来、按 Id 去重、逐个调用 `OnLoad`。

分辨方法是「它改不改玩法」：只改数值的进 `trainer/`，会改变行为的（新姿势、新流程、新入口）走 `mods/`。
两者出问题时症状差得很远 —— 一个是某个数字不生效，一个是某个动作不触发 ——
混在一起会让排查从第一步就卡住。

扩展拿到的东西很少，这是有意的：日志、状态快照、状态变化事件、在面板上加一块自己的区域。
它拿不到内部状态，所以内部实现怎么改都不会把扩展弄坏。
新增能力靠「新增可选接口」，而不是往老接口里塞成员（C# 7.3 没有 default interface method，
往老接口加成员会直接让所有已发布的实现编译不过）。

## 直接下载用（不编译）

`dist/` 里就是成品：

- `汉堡店修改器-安装程序.exe` —— 双击，选游戏目录，装完即可
- `数值修改器.exe` —— 在游戏外编辑配置
- `18-9L-6_ED-7-45-45_C-LS.dll` —— 插件本体（手动安装时放进 `BepInEx/plugins/`）

> 手动安装的话，放进去的文件叫 `18-9L-6_ED-7-45-45_C-LS.dll` 也没关系 ——
> **BepInEx 靠反射读插件特性来识别，文件名不影响加载**。
> 用安装程序装的会是程序集名（那一串像算式的东西），两种都能用。

---

## 编译

**前置**：.NET SDK（`net472` 目标，Windows）、BepInEx 5.4.x。

### 1. 准备引用

插件需要游戏的程序集才能编译，但**本仓库不含它们**。请：

1. 在仓库根目录建 `refs/` 目录
2. 从**你的**游戏安装目录复制这些（通常在 `<游戏目录>/<游戏>_Data/Managed/`）：

```
UnityEngine.dll
UnityEngine.CoreModule.dll
UnityEngine.IMGUIModule.dll
UnityEngine.InputLegacyModule.dll
UnityEngine.TextRenderingModule.dll
UnityEngine.ImageConversionModule.dll
UnityEngine.PhysicsModule.dll
UnityEngine.UI.dll
UnityEngine.UIModule.dll
UnityEngine.TextMeshPro.dll        （如有）
```

3. 从 BepInEx 发行包复制：

```
BepInEx.dll
0Harmony.dll
```

### 2. 编译

```bash
dotnet build plugin/BurgerShopModder.csproj -c Release
dotnet build trainer/BurgerShopTrainer.csproj -c Release
```

产物落在 `dist/`。

### 3. 安装程序（可选）

```bash
powershell -ExecutionPolicy Bypass -File installer/make_payload.ps1
dotnet build installer/Installer.csproj -c Release
```

`make_payload.ps1` 会把 `dist/` 的成品与 BepInEx 打包成 `installer/payload.zip`，
再内嵌进安装程序 exe。

---

## 功能概览

面板分八栏。**前六栏按你正在跟角色的哪个姿势互动来分**，后两栏是工具与信息：

```
玩家 / 口交 / 背榨 / 正骑 / 换装 / 系统 / 预设 / 关于
```

- **预设** —— 配置快照：保存 / 另存为 / 应用 / 删除，外加只读的 `default` 与 `autosave`
- **关于** —— 仓库地址、bilibili、反馈邮箱

同一套机制在三栏各叫各的名字 —— **口交「吸取」、背榨「索取」、正骑「榨取」**，
而且**参数三份独立**（`_Fella` / `_Osiri` / `_Sit`），改一栏不影响另外两栏。

### 主要功能

- **绝顶动摇** —— 绝顶值累积时会按档位产生衰减正弦波动（顿挫 / 痉挛 / 深陷 / 迟疑 / 潮汐），
  按 R 可以稳住
- **绝顶适应** —— 动摇结束后临时调整幅度，结束严格还原，带安全闸防止循环不收束
- **余韵** —— 连榨结束后的一段额外状态，可调累积与发动条件
- **束缚之吻** —— 正骑专用的独立调速（进入吻与触发连榨是两件事）
- **Manman 区** —— 与「打屁股」对称的判定区，涨榨取欲并给坐姿动作速度冲量
- **配置预设** —— 存 / 另存为 / 应用 / 删除命名快照；`default` 回到出厂状态，`autosave` 撤回上一次覆盖
- **游戏构建核对** —— 启动时比对游戏程序集指纹，版本对不上会明确告诉你

### 一些设计上的取舍

- **参数三份独立** —— 同一个参数在三种姿势各有各的值，改一栏不影响另外两栏
- **配置双写入者安全** —— 游戏内面板和外部编辑器同时改也不会互相覆盖
- **覆盖前留退路** —— 应用预设、迁移配置之前都先备份；应用预设时的备份写进 `autosave`，一次点击就能退回来

详细说明见 **[`使用说明.md`](使用说明.md)**。

---

## 调试用命令通道

插件提供一个**文件式命令通道**，可以用脚本驱动游戏（不碰键鼠），
写 `BepInEx/l2d_dump/cmd/in.txt` 即可：

```bash
bash tools/gcmd.sh states          # 状态机快照
bash tools/gcmd.sh manman          # HitArea_Manman 诊断
bash tools/gcmd.sh xcheck          # 逻辑交叉检查（23 条不变量）
bash tools/gcmd.sh demand status   # 索取/榨取模式状态
```

脚本需要 `tools/gamepath.txt` 指向你的游戏目录（**该文件不入库**）：

```
<游戏目录>
```

---

## 文档

| 想找什么 | 去哪 |
| --- | --- |
| 怎么用、每个参数是什么 | [`使用说明.md`](使用说明.md) · [`MANUAL.md`](MANUAL.md) |
| **现在还有什么没修** | [`已知问题.md`](已知问题.md) · [`KNOWN-ISSUES.md`](KNOWN-ISSUES.md) |
| **某个功能为什么长这样**（逆向发现、踩过的坑） | [`工程笔记.md`](工程笔记.md) · [`ENGINEERING-NOTES.md`](ENGINEERING-NOTES.md) |
| 每个版本改了什么 | [`更新日志.md`](更新日志.md) · [`CHANGELOG.md`](CHANGELOG.md) |

**英文读者**：`README-eng.md`、`MANUAL.md`、`KNOWN-ISSUES.md`、`CHANGELOG.md`、`ENGINEERING-NOTES.md`
是完整英文版，与中文版同结构。

`工程笔记.md` 有 **45 条**历史记录 + **5 篇**附录 + **5 条** S 系列，
每条都写了**症状 / 根因 / 修法 / 教训**。开头有一张**目录**，可以直接跳到某一条。

`已知问题.md` 是它的**派生视图** —— 只列还没解决的，
每条的状态一行写清，编号与工程笔记对应。

踩过的坑包括：

- Harmony 挂错类会**静默失败**（同一个方法名可能属于不同的类）
- 游戏的动画有**两种播法**（混合器 `*.State` 与层上 `Play` 的 `*.CurrentState`），调速逻辑两种都要覆盖
- **鼠标与触摸走两条完全不同的路**（静态字段 vs 方法返回值）
- 三份参数下，`set` 命令落在哪个物理键上**取决于当时的姿势**

---

## 代码签名

**三个可执行文件都带签名**，签的是 **S.M.Y.T.**（自签证书，不是商业证书）。

```
18-9L-6_ED-7-45-45_C-LS-Installer.exe   O=S.M.Y.T., CN=S.M.Y.T. External Communications Sub-Committee
18-9L-6_ED-7-45-45_C-LS-Trainer.exe     O=S.M.Y.T., CN=S.M.Y.T. External Communications Sub-Committee
18-9L-6_ED-7-45-45_C-LS.dll             O=S.M.Y.T., CN=S.M.Y.T. External Communications Sub-Committee
```

自己可以核实：

```powershell
Get-AuthenticodeSignature "18-9L-6_ED-7-45-45_C-LS-Installer.exe" |
    Select-Object Status, @{n='Signer';e={$_.SignerCertificate.Subject}}
```

### 为什么是自签，不是商业证书

一张证书的 **organization 字段是发证方填的**。商业 CA 按一个**经过审核的法人实体**去填，
它要看营业执照。S.M.Y.T. 不是公司，也不该为了一个字段去变成公司。

所以自签不是"买不起证书的将就"，**它是唯一能如实写明这是谁做的那种形式** ——
信任的根留在做东西的人手里，而不是留在某个能单方面吊销、改条款、或者哪天不存在的公司那里。

### 这意味着什么，说清楚

| | 商业 CA | 自签（本项目） |
| --- | --- | --- |
| organization 字段 | 来自被审核的**公司** | 自己的声明 |
| 信任根 | CA 的，不公开、不可审计 | **你的，你自己持有** |
| 被吊销 | CA 可以单方面吊销 | 没有人能，也不需要 |
| 在信任该证书的机器上验通 | 是 | 是 |
| **在陌生人的机器上验通** | 是 | **否** |
| **消除 SmartScreen 警告** | 是 | **否** |

**所以：这个签名不解决 SmartScreen 警告，也不解决杀毒误报。**

第一次运行时仍可能出现「Windows 已保护你的电脑」——
点「更多信息」→「仍要运行」。

（这一条**即使换了商业证书也可能出现**：SmartScreen 还要累积"下载量信誉"。）

### 杀毒软件可能报毒，原因是可以解释的

| 项目里的东西 | 为什么会被误判 |
| --- | --- |
| `winhttp.dll`（BepInEx 的 Doorstop） | 它**替换游戏目录里的系统 DLL** 来注入代码，这正是外挂的典型手法 |
| `18-9L-6_ED-7-45-45_C-LS.dll` | 运行时修改游戏内存里的数值 |
| 安装程序 | 往游戏目录写文件、改 `doorstop_config.ini` |

**行为上它确实像外挂**，因为它就是。区别只在于：它是你自愿装的，只改这一个游戏。

### 怎么确认你下到的文件没被改过

**签名和 SHA256 一起用。**

签名证明「这是 S.M.Y.T. 签的」，校验和证明「你拿到的和发布的是同一份」。

```powershell
# 1. 下载 exe 和 SHA256SUMS.txt 到同一个目录
# 2. 算你自己的哈希
Get-FileHash "18-9L-6_ED-7-45-45_C-LS-Installer.exe" -Algorithm SHA256
# 3. 和 SHA256SUMS.txt 里的那行比，一样就没被动过
```

v1.0.338 的值是：

```
345ada2a10c6d172ed5d9a5236e7dedd58d246937ab2624c445f64d8ff3c532d  18-9L-6_ED-7-45-45_C-LS-Installer.exe
5ff9484634e0f941ddc98b23cbcd03eaacc6a71a76927037ce3ffee07de43d46  18-9L-6_ED-7-45-45_C-LS-Trainer.exe
c10b299b3ff357b146f948c191f88c6394db456d0d5877a238952a6f88003fa3  18-9L-6_ED-7-45-45_C-LS.dll
```

**校验和对不上就别运行**，那说明文件在中途被改过。

每次签名都记在仓库里的 [`SIGNINGS.ndjson`](SIGNINGS.ndjson) ——
同时记签名【前】和【后】的 SHA256，所以它回答两件事：
打进签名的是哪个文件，签完发布的是哪个哈希。

`file` 与 `from` 两个字段只记文件名，不记路径。
2026-12 之前那一批记的是完整本机路径，git 历史保留原样没有改写 ——
改写历史会让所有提交的哈希都变，已发布的 tag 也会指向别处，代价比这几行目录名大得多。

### 直说的话

**校验和能证明「你拿到的和我发布的是同一份」，但证明不了「我发布的东西本身是善意的」。**
这个判断只能你自己做。仓库是全开的，代码都在这儿。

## 常见问题

### 装的时候报「此 BackgroundWorker 声明它不报告进度」

**这是 v1.0.0 和 v1.0.1 的 bug，v1.0.2 已修。**

```
此 BackgroundWorker 声明它不报告进度。
请修改 WorkerReportsProgress 以声明它报告进度。
```

请到 [Releases](https://github.com/Nesarf/FourNightsAtTheBurgerShop-GameTrainer/releases)
下最新的 `18-9L-6_ED-7-45-45_C-LS-Installer.exe`。

**不用先卸载**，直接下新的重装即可。

（这条提醒留着，因为可能还有人手里是旧版。）

### 装完进游戏按 F9 没反应

按顺序查：

1. **装对目录了吗** —— 游戏目录里应该能看到 `BepInEx` 文件夹和 `winhttp.dll`。
   如果装到别的地方去了，用安装程序的「卸载还原」清掉再重装。
2. **游戏是不是从别的入口启动的** —— 有些启动器会跳过 `winhttp.dll` 的注入。
   直接双击游戏目录里的 `Four Nights at the Burger Shop.exe` 试试。
3. **看日志** —— 游戏目录下 `BepInEx/LogOutput.log`。
   正常加载会有 `数值修改器已加载 — F9 开关面板` 这一行。

### 想恢复成原版

用安装程序的「卸载还原」按钮，或者双击游戏目录里的入口 exe 点「卸载」。

**它是按安装清单精确删除的**：只删这次装进去的文件，
不会碰你自己原有的 BepInEx，也不会碰你的存档和配置。

### 配置文件在哪

```
<游戏目录>/BepInEx/config/nesarf.burgershop.modder.cfg
```

从旧版本升级时**会自动迁移**（旧格式的值会搬到新格式，并自动备份）。

## 许可

代码以 MIT 许可发布（见 `LICENSE`）。

**游戏本体、其素材与程序集的一切权利归原作者所有。**
本项目只包含自己编写的代码，不包含也不分发任何游戏内容。
