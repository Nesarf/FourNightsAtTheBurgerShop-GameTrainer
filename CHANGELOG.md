> This changelog is an English translation of the Chinese original, [更新日志.md](更新日志.md); the Chinese version is authoritative.
> Where the two disagree, trust the Chinese text and fix this file instead.
> Everything below follows the original structure exactly: same versions, same order, same entries.

# Changelog

This project follows [Semantic Versioning](https://semver.org/).

The detailed **root cause / fix / lesson** for each item lives in [`ENGINEERING-NOTES.md`](ENGINEERING-NOTES.md);
the `#N` after an entry is its number in that file.

---

## v1.0.338

**The manual now covers Tonic and Syrup; both READMEs now list `tools\` and the source folders.**

v1.0.333–337 put the community tools under `tools\`, but the manual had no section about them — a player seeing `tools\Tonic.exe` and `tools\Syrup.exe` could not tell what they were. The "what gets installed" table now has a `tools\` row, and section 3 is followed by "3a. After installing: Tonic and Syrup", covering Tonic's judgment groups, enable/disable and ordering, Syrup's manifest, validation, compile and export, and both command lines.

The README's "what is in here" table used to list only plugin / trainer / installer / tools; it now also lists tonic / syrup / deployer / launcher / shared, and the "what the game folder gains" table gains its `tools\` row. `KNOWN-ISSUES.md` was left alone — all three items need real play to move forward, and this change does not touch them.

## v1.0.337

**Syrup names the references it cannot find, and stops hard-coding the `Managed\` folder name.**

### Naming them

"No reference assemblies" used to appear only when nothing at all was found; a single missing `netstandard.dll` went silently to the compiler and came back as CS0012, a message whose literal meaning is far from the real cause. The four references that are always needed (`BepInEx.dll`, `0Harmony.dll`, `Assembly-CSharp.dll`, `netstandard.dll`) are now listed one by one, with where they belong: `*_Data\Managed\` and `tools\BepInEx\core\`. Missing modules are still only mentioned, since different Unity versions export different sets and a missing one may go unused.

### The folder name

The `Managed\` path was hard-coded to `Four Nights at the Burger Shop_Data`. If the game ever renames its build folder, Syrup would find no references at all and the player would still see the same sentence. It now looks for the single `*_Data\Managed`; with more than one candidate it does not guess — a guess there produces a dll compiled against somebody else's assemblies, and that only explodes inside the game.

### Verified

A `FakeGame_Data\Managed\` containing only one `UnityEngine.dll` was placed in the fixture: `--compile` reports the four missing references by name and exits 1. Finding the folder is verified at the same time — its name is not the hard-coded one.

### Version

All six programs and the installer are at 1.0.337.0, signatures Valid.

## v1.0.336

**The installer payload turned from a procedure into a manifest.**

### The manifest

`installer\payload.manifest` writes down what the payload holds, line by line: an action (`file` / `dir`), a source, a destination. `Deployer.exe --payload <manifest> --out <zip>` reads it, with `${dist}` `${refs}` `${bepinex}` `${root}` `${installer}` supplied on the command line. Asking "what goes into this build" is now reading a list instead of reading a ps1.

### The script only fetches

`installer\make_payload.ps1` shrank from 168 lines to 80: unpack BepInEx, fetch the compiler, then call the Deployer. Keeping the download in the script is deliberate — a program handed to players should not carry network fetching.

### Equivalence

The manifest-built payload was compared entry by entry with the old script's output: both have 47 entries, and neither has a file the other lacks. Size went from 8.12 MB to 7.88 MB, which is `ZipFile.CreateFromDirectory` compressing differently from `Compress-Archive`; the entry set is identical.

### Version

All six programs and the installer are at 1.0.336.0, signatures Valid.

## v1.0.335

**Packing the community bundle moved from a script into the Deployer.**

### One command

`Deployer.exe --community <source dir> --out dist\community-tools.zip` reads the source directory (`Tonic.exe`, `Syrup.exe`, `Deployer.exe`, plus `syrup-net\` or a ready `syrup-net.zip`), splits it into segments, checks itself, and writes one zip. `tools\make-community-pack.ps1` is gone.

### Two self-checks

Every payload must join back byte for byte; the output directory may hold exactly one executable, and it must be the Deployer itself. Neither failure shows up while packing — both surface later as "the deployer says a segment is missing" or "I double-clicked something that should not exist".

### Sharing the convention with the deploy side

Splitting is `SplitOne`, joining is `Assemble`, and both live in the same class, so packing and unpacking cannot drift apart. `--pack` remains for the installer payload; `--community` is one layer above it.

### Version

All six programs and the installer are at 1.0.335.0, signatures Valid.

## v1.0.334

**Syrup has a command line too, and each subcommand calls the method the window calls.**

### Three subcommands

`--validate <pack dir>` reads the manifest and runs `DeepCheck`; `--compile <pack dir> [source.cs]` builds the dll into the pack (falling back to `Plugin.cs`); `--export <pack dir> [target.zip]` packs it (defaulting to the desktop, and validating first with the same judge). Exit codes: 0 = fine, 1 = problems, 2 = wrong usage or something missing in the environment.

### Why not a second implementation

"Validate before writing it in" is what this program promises, and a script cannot open the window. If the command line carried its own judge, an author would eventually meet "the window says fine, the command line says otherwise" — and once that happens, neither verdict is trusted. So `FindCompiler`, `CollectReferences` and `DeepCheck` became static and take the paths they need, and the compile core moved out of `Compile()` into `CompileInto`, called by both.

### What was verified

On the fixture: `--validate` on `ccc-parcel` reports "this asset pack has nothing but a manifest" and does **not** report a missing `base-api` (so the provides rule holds on the command line too); on `eee-lost` it reports the missing `test.nonexistent`; `--export` produced a 409-byte zip; `--compile` without a source exits 2 and says how to call it.

What was not verified is a successful compile: the fixture has no BepInEx, no `Managed\`, and no bundled Roslyn, and reaching into the real game directory to get them is not worth it. Compiling from the window was verified at v1.0.330, and the shared path after the extraction is the same code.

### Version

All six programs and the installer are at 1.0.334.0, signatures Valid.

## v1.0.333

**Tonic has a command-line entry, and it installs through the same method.**

### Why

Drop installation goes through OLE's `IDataObject`, which a script cannot simulate, and a player whose drop does not work had no second route. `Tonic.exe --install <dir or zip> [more…]` fills that gap: no window, just install.

### How it stays one implementation

`InstallOne`, `InstallFromDirectory` and `InstallFromZip` became static and take `modsPath` explicitly, so the drop handler and the command line call the same code. An implementation that exists only for verification eventually disagrees with the real one — the same rule that has Tonic and Syrup share `FindMissingRequires`.

### The rules did not change

It creates no directory: if the game cannot be located it says so, it does not guess, and it does not build a mods\ in the download folder. Exit codes: 0 = all installed; 1 = at least one failed; 2 = game not found, or the game directory has no mods\. Output attaches to the parent console (`AttachConsole`) and falls back to the exit code alone; nothing on this path shows a dialog — under a script, a modal window is a hang.

### Verified

A zip built from `aaa-base` in the fixture: `装好了：tonic-cli-test.zip -> …\mods`, exit code 0, and `mods\tonic-cli-test\` holds both `mod.json` and `base.sheet.txt`. Installing it again: `已经有了，先自己处理掉那个再拖`, exit code 1.

### Version

All six programs and the installer are at 1.0.333.0, signatures Valid.

## v1.0.332

**Three ways Syrup could cost an author, fixed together.**

### The dependency rule existed twice

v1.0.331 taught Tonic to report missing dependencies, judged by one rule: a `requires` entry is met by an **enabled** package's `id` or by its `provides`. Syrup's validate tab carried its own hand-written loop that recognised package ids only — on the same fixture, Tonic called `ccc-parcel` fine (its `base-api` comes from `aaa-base`'s `provides`) while Syrup would report it as missing a dependency.

Two implementations eventually disagree, and these already had. Syrup now calls `ModManifest.FindMissingRequires`, the same line of code Tonic uses. One consequence follows from that: a disabled package no longer satisfies a dependency, which is the rule Tonic already had.

### Export used to land in mods\

`ExportZip` opened its save dialog at the parent of `_packDir`, which is `mods\` — while the comment above the same method explains why not: a zip sitting there gets read as a package. Tonic files it under "things that are not packs", and the player reads that as their mods being broken.

The default is now the desktop, and the export tab's explanation says so. Where it goes is still the author's choice.

### Export used to validate nothing

"Validate before writing into the game directory" is this program's promise, and exporting is delivery too — whoever receives the zip unzips it straight into mods\. Export now reads the `mod.json` **on disk** first (edits still sitting in the editor are not in the zip, so they are not what gets checked), and asks before going ahead when the manifest does not read or the package still has problems. The default button on that prompt is Cancel.

### Version

All six programs and the installer are at 1.0.332.0, signatures Valid, subject `O=S.M.Y.T., CN=S.M.Y.T. External Communications Sub-Committee`.

## v1.0.331

**Tonic now tells you when a package is missing something it needs.**

### What it was doing

`requires` and `provides` have been in the manifest schema since version 1, and nothing read them. `ModManifest` carried the fields with the comment "not enforced in the first version, kept so that adding dependencies later is not a breaking change". That later is now.

The symptom was quiet: a package declaring `requires: ["some.base"]` with that base absent looked exactly like a package that worked. Tonic listed it as normal, the summary said zero conflicts, and the player found out in the game — where a package that silently does nothing looks like a broken mod rather than an unmet dependency.

### How a dependency counts as met

Two ways. Either an enabled package has that `id`, or an enabled package lists it in `provides`. Both count, because `requires` states a need and the author may express it either as a package name or as a shared capability name. Recognising only package names would make `provides` a field nothing ever reads; recognising only capability names would make the simplest case — "I depend on that package" — require a detour.

**A disabled package satisfies nothing.** It is not loaded, so what it would have provided is not provided. This is the same rule as conflict detection, pointing the other way: there the disabled package stops occupying a target, here it stops supplying a provides.

### How Tonic shows it

The status column says "缺依赖：<id>" and the row is Crimson. Missing-dependency rows sort **above** conflicts, because a package with an unmet dependency certainly cannot run while two conflicting packages may coexist — reading top to bottom, the player fixes the real blockers first. The summary line counts them separately: without that the player reads "3 packages, 0 conflicts" and goes looking for the problem in the game.

Four groups now order the list by "can this package run": unreadable manifests, then missing dependencies, then conflicts, then normal.

### What Tonic deliberately does not do

It does not fetch the missing package. The tool has no download source, and guessing which repository a bare id came from is not help. It also does not block loading — Tonic is a manager, the plugin is what loads mods, and implementing "don't load when a dependency is missing" twice would eventually disagree with itself.

### Verified

Eight packages in a fabricated mods directory: one normal, one satisfied by package id, one satisfied through `provides`, one disabled, one missing a nonexistent id, one requiring a *disabled* package's id, and two clashing on the same target. The screenshot shows exactly the intended result: two red missing-dependency rows at the top, two orange conflict rows, one grey disabled row, and a summary reading "8 packages, 1 conflict, 0 unreadable; 2 packages missing dependencies".

### Version

All artifacts at 1.0.331.0, signatures Valid, subject `O=S.M.Y.T., CN=S.M.Y.T. External Communications Sub-Committee`.

## v1.0.330

**Syrup became a real mod devkit, and Tonic became a real mod manager.**

### Syrup: four tabs instead of one text box

The previous version could only write a manifest. A mod is more than a manifest, so the author still had to leave the window four times: open the folder, copy the assets, find a compiler, zip the result. The window is now four tabs matching those four jobs.

**Manifest** — the previous editor, unchanged, plus a package selector at the top of the window that all four tabs share. Choosing an existing package loads its manifest; choosing "new" does not clear the editor, because a half-written manifest must not disappear because someone clicked a dropdown.

**Files** — what the package actually contains, with import and delete. The manifest is deliberately excluded from the list: it has its own tab, and mixing it in makes "how many assets does this package carry" impossible to count.

**Compile** — C# source in, dll out. See below.

**Export** — the whole package as a zip, placed beside the package directory rather than inside `mods\`. Anything inside `mods\` is read as a package, and a zip is not one; it would appear in "folders with no manifest" and make the player think their mods are broken.

### The compiler ships with the tool

A player should not have to install a .NET SDK to compile a mod. Two toolchains are now available, and the compile tab says which one is in use:

- **Bundled Roslyn** — `Microsoft.Net.Compilers.Toolset` (net472), cut down from 24 MB to 14 files and 15 MB: C# only (Visual Basic dropped), 64-bit symbol reader only (arm64 and x86 dropped), and `csi` / `vbc` / `VBCSCompiler` / scripting assemblies / MSBuild tasks and `.targets` dropped, because we invoke `csc.exe` directly and never go through MSBuild.
- **System `csc.exe`** — the one Windows already has. Zero extra files, but it is the pre-Roslyn generation and stops at C# 5: no string interpolation, no `?.`, no `nameof`.

The bundled one takes priority. Only it is given `/langversion`, because passing that to the system one is a hard error that reads like the author typed the wrong version.

References are taken entirely from the player's own game directory — `BepInEx\core\` and `Managed\` — so no game file is redistributed. Two constraints were measured rather than assumed: `Managed\netstandard.dll` must be passed as a bridge (without it, `System.Object` is reported as living in an unreferenced assembly), and `/nostdlib` must not be used (it makes `System.dll` and `System.Core.dll` each appear twice and hits a duplicate-reference error).

### Tonic: enable/disable, load order, drag-install, uninstall

**Enable/disable** is a marker file, `mods\<id>\.disabled`, not a rename and not a move. Renaming would make the manifest vanish, so the scanner would classify a package the player had just disabled as "a folder with no manifest" — they would think the package broke. Moving it elsewhere requires the manager to create a directory, and creating directories belongs to the installer and the deployer. The marker occupies neither side: the manifest is still read, the package is still recognised, and the author's `mod.json` is not touched, so disabling and re-enabling never corrupts it.

Conflict detection now skips disabled packages. A disabled package is not loaded, so the targets it claimed are not claimed. Counting it would mean a player who just disabled the conflicting package still sees the conflict warning.

**Load order** is `mods\order.txt`, one package id per line. Order is the machine's decision, not the author's: the same package can sit at different positions on two machines while the author's `mod.json` must be byte-identical on both. Packages not listed sort after the listed ones by folder name — a default of "not listed means not loaded" would let a freshly dropped package fail silently.

**Drag-in install** accepts a folder with a manifest or a zip. A zip is unpacked into `mods\.tonic-staging-<guid>\`, validated, then renamed into place; a rename on the same volume is atomic, so the player sees either nothing or a complete package.

**Uninstall** deletes the package's own directory and nothing else.

### Fixed

`Payload.Restore` and `RestoreBundle` returned `Assemble`'s success as failure, so all three payloads were skipped silently and `tools\` ended up holding only the install manifest — with no "segment not found" line in the log, because the failure was reported as success.

### Version

All artifacts at 1.0.330.0, signatures Valid, subject `O=S.M.Y.T., CN=S.M.Y.T. External Communications Sub-Committee`.

## v1.0.329

**The installer now carries every optional part, and the user picks which to write.**

### What it was doing

The installer released one fixed set of files. The community tools arrived as a single extra checkbox bolted onto that, which does not survive a second optional part: each one needs its own skip check, its own layout row and its own command-line flag, and any that nobody wired up silently stayed installed.

### What the installer does now

The payload describes itself as a component table. Each component owns the top-level names it covers — `BepInEx`, `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version` and `mods` for the core; the root entry and `trainer\` for the standalone trainer; both manuals; `tools\` for the community tools. `Install` releases an entry only when its component is selected, or when that component is mandatory.

The checkboxes are generated from that table rather than written by hand, so a fifth component costs one table row and no layout work. An entry no component claims is still installed, deliberately: a top-level file added without registering it must not vanish silently.

The core component is mandatory and disabled in the UI, so the one thing the mod cannot start without cannot be unticked. The rest follow the table's defaults: trainer and manuals on, community tools off.

The command line gained `--all` and `--only a,b`, sharing the same table and the same decision function as the UI, so both entry points produce the same directory from the same selection.

Four selections were measured on clean directories: default 30 files with `tools\` never appearing at all, `--only core` 25, `--all` 33, `--only core,community` 28. Uninstall removes all 33 and leaves the game executable.

### Also fixed

Four source version constants were still 1.0.328 while every csproj said 1.0.329, so the installer title, the `BepInPlugin` attribute, the plugin version string and the host API version all reported a version that had already shipped. All four are now 1.0.329.

### Version

All artifacts at 1.0.329.0, signatures Valid, subject `O=S.M.Y.T., CN=S.M.Y.T. External Communications Sub-Committee`.

## v1.0.328

**The panel now names the methods likely to fail before the game calls them.**

### What was going wrong

Harmony builds a detour at runtime by moving the original method body into a generated one. Some IL survives that move worse than others, and the clearest case is `starg`, a write back into a parameter. On one player's build `PlayerControl.HPChange` and `PlayerControl.EcstasyChange` both threw `IL Compile Error` while every patch was reported as installed. Whether the body contained `starg` was exactly the line between those two and the methods that worked.

### What the plugin does now

At start-up it reads `Assembly-CSharp.dll` once with Mono.Cecil, walks every method it has patched, counts `starg` in each body, and names the ones that have any. A method that contains one is not broken; it is the one that will fail if this build's IL disagrees with ours.

It runs after the patch audit, because that is the first moment Harmony's patch table is complete. The whole check sits inside a try/catch — a diagnostic must never be the reason the plugin fails to load.

The log alone would be read by whoever already suspected something. The panel line is read by everyone: `已扫 58 个目标，其中 2 个含 starg`.

### Verified in the game

On the Ver 1.2 build the scan found exactly two methods: `PlayerControl.HPChange` (1 `starg`) and `PlayerControl.EcstasyChange` (1). That matches an independent Cecil disassembly of the same file and is the same pair the player reported. The other 56 of the 58 targets produced no warning.

### Version

All four artifacts at 1.0.328.0, signatures Valid, subject `O=S.M.Y.T., CN=S.M.Y.T. External Communications Sub-Committee`.

## v1.0.327

**A false "duplicate extension Id" warning is gone, and the extension layer was exercised in the game for the first time.**

### What the warning said, and why it was wrong

Every start-up reported that an extension Id was already loaded and the later one would be skipped. Two scans run on purpose: the first at frame one, the second after frame three, because BepInEx loads plugin dlls one at a time — a dll sitting behind this plugin in the folder is not in the AppDomain yet when the first scan runs.

The second scan walked the same types again, and `Activator.CreateInstance` ran before the Id check. So each type was instantiated a second time, its Id read, found duplicated, and thrown away. Nothing was broken; the duplicate really was skipped. But the warning described the scanner talking to itself, not two mods colliding — and a player who reads "Id already loaded" goes looking for a mod they installed twice.

A set of already-tried types now short-circuits that path. The warning appears only when two different types really do claim the same Id.

### The extension layer, run rather than only compiled

This is the first build where the contract was exercised end to end. A probe dll placed in `mods\` was found by the first scan; `OnLoad` ran with a working host; `GetState()` returned a coherent snapshot (all zeroes and an empty pose on the title screen, which is correct — there is no player object yet); its panel section drew inside the panel; the second scan loaded nothing.

The same run also confirmed the per-group patch status line on the panel: eight groups, all installed, one line instead of eight log entries.

### Version

All four artifacts at 1.0.327.0. Signatures Valid, subject `O=S.M.Y.T., CN=S.M.Y.T. External Communications Sub-Committee`.

## v1.0.326

**The game folder now has two named layers, and one entry point at the root.**

### One patch group no longer takes the rest down with it

Every patch used to be installed inside a single `try` block — seven groups, one failure. A report from a player on a different game build made the consequence concrete: `PlayerControl.HPChange` failed to compile on their `Assembly-CSharp.dll`, the exception unwound the whole block, and the outfit swap, the DLC fix, the activity log and the dialogue skip were never patched. The panel still opened, so from the player's side the modifier looked alive while almost nothing worked.

Each group now runs in its own `try`. A failed group records its exception, names itself on the panel, and the remaining groups still install. The panel shows "patch groups: 6/8 installed" plus the ones that failed, instead of one line in a log file nobody reads.

### An extension contract, so other people can build on this

Only two members of `Plugin` were `public`; the other 271 were `internal`. Nobody could attach anything to this plugin — the choices were to install the whole thing, or to patch the same game methods and compete for them.

`Api/BurgerShopApi.cs` adds a small public contract: `IBurgerShopExtension` (what a mod implements), `IBurgerShopHost` (what the host offers — logging, a state snapshot, a state-change event, a panel section), and `BurgerShopState` (a read-only snapshot of six fields). It references no internal type, so the contract does not break when the implementation changes.

Extensions load from `mods/` in the game folder, not from `BepInEx/plugins/`. A dll in `plugins/` is a plugin in its own right and competes for the same game methods; a dll in `mods/` is loaded by this plugin, deduplicated by `Id`, and handed only the host interface.

### Two layers and one entry point

`mods/` holds behaviour-changing extensions. `trainer/` holds the numeric side. The split exists because the two fail differently — one shows up as a number not applying, the other as an action not firing — and mixing them makes the first step of any bug report "which half is this".

The root of the game folder now holds a single entry point. It keeps the name `18-9L-6_ED-7-45-45_C-LS-Trainer.exe` — the same name the trainer itself used before — so desktop shortcuts created by earlier versions keep working; what sits behind that name is now a launcher. The trainer itself moved to `trainer/`, and the launcher starts it from there, next to the installer, the uninstall script, the manual and the `mods/` folder.

### Version

All four artifacts at 1.0.326.0: the plugin dll, the trainer, the launcher, the installer. Signatures Valid, subject `O=S.M.Y.T., CN=S.M.Y.T. External Communications Sub-Committee`.

## v1.0.325

**The signing subject is now `S.M.Y.T. External Communications Sub-Committee`.**

### The publisher name

The certificate's subject used to be `O=S.M.Y.T., CN=S.M.Y.T. Code Signing`, and that whole string is what Windows shows as the publisher under Digital Signatures in a file's properties. This version uses `O=S.M.Y.T., CN=S.M.Y.T. External Communications Sub-Committee`.

The subject is part of the certificate, so it cannot be changed at signing time — the only way is a new certificate. The new one has thumbprint `7F14193370A03917BA1AF801A9FF9137FB42D495` and is valid until 2031-12-05. The outgoing certificate and its private key are archived under the signing toolchain's `history/`, so files signed earlier still verify.

### This machine has to trust it again

A self-signed certificate is its own root. After a change like this, the new `.cer` has to go into the trusted root store on this machine, otherwise signatures report an unknown error.

### Version

All three artifacts at 1.0.325.0, signatures Valid, subject `O=S.M.Y.T., CN=S.M.Y.T. External Communications Sub-Committee`.

## v1.0.113

**The dll and trainer the installer puts in the game folder are now signed.**

### The problem

`payload.zip` was built before signing, so the dll and trainer inside the installer were the unsigned bytes. After a user installed, the two files in the game folder carried no signature — signing only covered the installer itself.

The consequence: a signature proved "the exe you downloaded came from S.M.Y.T.", and could not prove "the dll installed into the game came from S.M.Y.T.".

### The fix

The build order changed:

1. Build the plugin dll and the trainer
2. Sign those two artifacts
3. Build the payload from the signed artifacts
4. Build the installer, embedding that payload
5. Sign the installer

The packing script did not change; the order of execution did. It used to be "build, pack, build installer, sign" — signing came after packing. Now it is "build, sign, pack, build installer, sign", so the installer carries bytes that were already signed.

### Version

All three artifacts at 1.0.113.0, signatures Valid. The dll and trainer that land in the game folder are signed too.

## v1.0.112

**The trainer no longer drags an `.exe.config` along.**

### What that file was

The game folder used to gain an `18-9L-6_ED-7-45-45_C-LS-Trainer.exe.config` — a name stacking `exe` and `config` as two extensions. It is generated by MSBuild for .NET Framework programs, and its whole content is one `supportedRuntime` line (v4.0 / net472).

That line is redundant: the exe's PE header already states the CLR version, and it starts without it. Its only contribution was one odd-looking name in the game folder.

This version switches the generation off in `trainer/BurgerShopTrainer.csproj` (`GenerateSupportedRuntime`) and drops it from the packing list. The CLR looks for a configuration file only as `<full exe name>.config`, so it cannot survive under a shorter name — as `18-9L-6_ED-7-45-45_C-LS.config` the file would be present and unread.

A copy that an older version already put in the game folder is removed during the upgrade.

### Version

All three artifacts at 1.0.112.0, signatures Valid.

## v1.0.111

**After verification passes, the install button can be clicked.**

### Install button

v1.0.110 had a dead end: finishing verification only called `RefreshButtons`, and that method updated the uninstall button and never touched install. The install button was disabled when the form was built and nothing ever restored it — so however clean the verification came out, the button stayed grey.

The verification gate now lives only in `DoInstall`, and the button no longer blocks anyone by sitting grey. Clicking install without verifying no longer bounces you back: it runs the verification right there, and carries on if it passes.

### Versions inside the installer

The v1.0.110 installer shipped the 1.0.108 dll and trainer — `payload.zip` is prepared ahead of time, and rebuilding the exe does not rebuild it. This round the payload was rebuilt, so the installed dll and trainer are both 1.0.111.

### Version

All three artifacts at 1.0.111.0, signatures Valid.

## v1.0.110

**Both executables now have an icon.**

### Icon

The trainer and installer executables now carry an icon, so Explorer, the taskbar and Alt+Tab no longer show a blank page.

It is the same image the installer window has been using all along (`installer/art.ico`, seven sizes from 16 to 256), not a second copy — changing the icon means changing that one file, and both executables follow.

The plugin DLL has no icon. That is not an oversight: Windows does not show icons for DLLs, and carrying one would only add a few hundred KB.

### Version

All three artifacts at 1.0.110.0, signatures Valid.

## v1.0.109

**Verify the game before installing anything.**

### Game integrity check

The installer now has a "Verify game integrity" button. It opens a window with a progress bar and a scrolling log, and it starts checking right away, five things:

**The game body** (are the three required files there, is `Assembly-CSharp.dll` one of the builds we verified), **the DLC** (the `four nights at the burger shop dlc` file in the root, does it start with UnityFS), **fixed parts** (BepInEx's injection trio plus core), **custom parts** (which plugins under `BepInEx/plugins` are ours and which are yours), and **the injection surface** (`BepInEx/patchers` and plugins whose names look suspicious).

### What blocks, what only warns

Exactly one thing blocks: **the game body is missing files**, or **BepInEx is only half installed**. In either case the plugin will not load after installing, and saying so up front beats letting someone wonder why nothing happened. When fixed parts are missing, the window prints the BepInEx 5.4.23.5 download link.

Nothing else blocks: **a missing DLC** (the trainer changes values in the game body and never reads the DLC, so it works either way), **plugins you installed yourself** (your call), **suspected malicious injection** (a warning is all we can honestly give; the judgement stays with you).

Until verification passes, "Install" stays greyed out.

### The trainer can check too

Its bottom row gained a "Check game integrity" button sharing the same logic as the installer, so the two can never hand you contradictory answers. It only reads; it changes nothing, whenever you press it.

### Renamed

The trainer installed into the game folder is now `18-9L-6_ED-7-45-45_C-LS-Trainer.exe`, matching the release asset name. The old `数值修改器.exe` and the `RaveForever.ogg` left by v1.0.107 are removed during installation.

### Command line

`汉堡店修改器-安装程序.exe --check [game folder]` verifies without installing; exit code 0 means nothing blocks.

### Regression

Real folder passes all five; a clean folder (no DLC, no BepInEx) is judged installable; a half-installed BepInEx is blocked with the download link; a suspicious plugin only warns; upgrading an old folder removes the old trainer and old song. All three artifacts at v1.0.109.0, signatures Valid.

---

## v1.0.108

**The song now plays during installation instead of landing in the game folder.**

v1.0.107 shipped it as an ordinary file, which left a 34 MB track sitting there that nothing ever played. This version takes a different route.

### It plays while the installer runs

The installer starts `RaveForever` (10:36) on launch and keeps playing through the progress bar, through closing the window, and through the modal `S.M.Y.T. / F.D.C.U.S.` box — it stops only when that box closes and the process exits.

The song is an **embedded resource of its own**, not part of the payload: it is unpacked to a temp file, handed to the decoder, and deleted when the process ends. Nothing extra appears in the game folder.

### Decoding does not depend on the system

The built-in WPF `MediaPlayer` cannot open it — on a machine without an Ogg decoder it fails with "received file failure", which is exactly the environment the installer gets sent into. So this uses `NAudio` + `NVorbis` (fully managed), with `Costura.Fody` weaving those dlls into the exe. It is still a single file; 35.6 MB became 36.1 MB.

### Silent mode stays silent

`--install` / `--uninstall` take the windowless branch and never reach `Application.Run`, so no music.

### Upgrading from v1.0.107

Delete `RaveForever.ogg` from the game folder **by hand once**. The manifest gets overwritten by the new one and uninstall cannot reach it. The installer carries a hash-checked cleanup for it, but that cleanup measurably did not fire — better to say so plainly than to leave something pretending to work.

### Regression

Install 31 files / song never reaches the game folder / set `TargetHp` then reinstall still 888 / uninstall keeps the config. GUI starts, temp file appears, normal window close removes it. All three artifacts at v1.0.108.0, signatures Valid.

---

## v1.0.107

**The installer now carries a song.**

### `RaveForever.ogg` ships with it

The installer drops this file into the game root: 34.4 MB, Ogg Vorbis. It ships **as-is**: the game does not load it, the trainer does not play it, it is simply there after installation.

That takes the installer from 1.2 MB to 35.6 MB — a one-time download cost instead of handing people a second file.

### It stays out of the repository

`installer/assets/` is listed in `.gitignore`. Ogg is already compressed, so git has nothing to squeeze, and one commit would pin 34 MB into history forever for something the build can live without. The packer uses it when present and prints a warning when absent, then builds normally.

### Uninstall

`RaveForever.ogg` has its hash in the install manifest, so uninstalling removes it — the installer really did put it there. Your own edited config file is still kept.

### Regression

Install 32 files / set `TargetHp` then reinstall still 666 / uninstall keeps the config and removes the song. All three artifacts at v1.0.107.0, signatures Valid.

---

## v1.0.106

**One label change and two fixes on the English side.**

### "restore default (100 / 100)" renamed

That button in the Player tab writes the HP / ecstasy caps back to 100/100 — the code default. In the shipped config those two are 300. One word, two different values, and no way for a user to tell which "default" is meant. It is now "reset to 100 / 100", which says what it does.

### Two fixes in English mode

- `default(factory state, read-only)` was missing the space before the parenthesis — the Chinese full-width bracket does not need one, the English half-width one does. A leading space was added to the translation
- The Presets tab had two hints saying the same thing (what to do after a misclick); one is gone. English text is longer, and with both in place the bottom of the panel was pushed out of view — even the `Preset folder:` line could not be shown

### Documentation

The Presets entry in 使用说明 / MANUAL now mentions `default` and `autosave` and no longer lists the "overwrite" button that was removed; both READMEs updated to match.

### Verification

Confirmed from an actual screenshot in English mode (`Language = en`): tab names and buttons all English, `default (factory state, read-only)` correctly spaced, `Preset folder:` visible, `Restore` button working.

Regression: install 29 / uninstall 28 keeping 1 / reinstall 29; all three artifacts at v1.0.106.0, signatures Valid.

---

## v1.0.105

**Fixes issue #4: the factory config now comes from the repository, the editor's "restore defaults" no longer crashes, and the preset list gained `default` and `autosave`.**

### The factory config: from "whatever the build machine has" to "the one in the repository"

`make_payload.ps1` used to copy `nesarf.burgershop.modder.cfg` straight out of the build machine's game directory, under a comment calling it the "default configuration". Shipping a config was never the problem — shipping *the current one* was, because it changes with whatever happens to be tuned on that machine, and nobody can say what a user actually installs.

The config itself is wanted: it differs from the code defaults in 114 entries and is a tuned feel, not an accident. It now lives in the repository (`installer/ship-default.cfg`) and packaging takes that file. It is in git, auditable, and unaffected by debugging on the build machine.

### "Restore defaults" in the editor

Three problems, fixed together:

1. **It crashed on every click.** `_settings` holds every key in the cfg; widgets exist for only the 13 the editor draws. The handler walked the first and indexed the second, so the fourteenth key threw `KeyNotFoundException`. It now skips keys it has no widget for.
2. **The default values were wrong.** Only four keys had a hardcoded default; everything else returned 0, which set those parameters to zero. The real defaults are read from the `# Default value` comment BepInEx writes above each key.
3. **Boolean defaults were always assumed false.** They now come from the same source.

### New: `default` (factory state) and `autosave` (current state)

Both are read-only. `default` is virtual; `autosave` is the one file with a fixed name.

- **default** writes every parameter back to the shipped factory config, falling back to the code default where that file has no entry. Internal state such as `ConfigVersion` is skipped — writing 0 back makes the plugin think the config was never migrated.
- **autosave** is the fixed slot for "the current state". Before any preset is applied, the current state goes into it, so undo is always one click away.

### What "save" means

- **"Save" writes only to autosave** and never touches a named preset
- **"Save as" is the only way to create a named preset**
- The old "overwrite" button in the list is gone — two entry points for one action only make people guess which is right

Picking the wrong preset or fiddling with values now only affects autosave; the presets you stored are never quietly rewritten.

### Verification

```
TargetHp 150 + Save                 autosave = 150
Save as "test"                      named preset = 150
TargetHp 200 + apply "test"         current back to 150, autosave = 200
TargetHp 120 + Save                 named preset still 150, autosave = 120
```

Root cause and lessons are in `ENGINEERING-NOTES.md` entry 47.

---

## v1.0.104

**Supports game Ver. 1.2, and fixes one event hook that had been missing all along.**

### Several known builds

The game carries no version number, and the author recompiles `Assembly-CSharp.dll` on every
update, so the fingerprint changes each time — but method names and signatures usually do not,
and the patches still attach. Only one fingerprint used to be recognised, so Ver. 1.2 reported
"does not match the development build" while all 43 mount points attached fine.

Known builds are now a table, and "fingerprint not recognised" no longer means "may not work":
the verdict reads "not in the known list, see the mount result". The table is also listed in
`README.md`.

### Event hooks: 10/11 became 11/11

`PlayerControl.EcstasyReset` has a zero-argument and a one-argument overload. The activity
recorder looked it up with `GetMethod(name)`, hit `AmbiguousMatchException`, and the catch
treated it as "not found". It now walks every method of that name and hooks them all.

The log line "event hook failed PlayerControl.EcstasyReset: Ambiguous match found." described
exactly this and sat there unattended — it only lost one class of event, nothing functional.
The table had also spelled the class `ECstasyReset` (capital C); fixed too.

### Verification

```
Ver. 1.2      assembly check: matches; 43 mount points; hooks 11/11
Regression    install 28 / uninstall 28 / reinstall 28
Static check  17 rules, 0 failed
```

---

## v1.0.103

**Fixes the close dialog added in 1.0.102: it flashed and vanished.**

Showing a `MessageBox` straight from `OnFormClosing` does not work — the modal box takes the
closing window as its owner, and the close that is already in progress disposes it right
away. The form now cancels that first close with `e.Cancel`, shows the dialog, and then
closes itself.

Verified by hand: closing the installer leaves the `F.D.C.U.S.` dialog up with
`S.M.Y.T. Production` in it.

### Verification

```
Regression      install 28 / over-install 28 / uninstall 28 / reinstall 28
Close dialog    user close shows and holds the dialog; command-line mode stays silent
```

---

## v1.0.102

**S.M.Y.T. Production now appears in three places.**

- Closing the installer as a user pops a dialog titled `F.D.C.U.S.` whose text is
  `S.M.Y.T. Production`. Only a user-initiated close triggers it — shutdown, a kill from
  Task Manager, and command-line mode all stay silent.
- The in-game panel and the standalone trainer each show `S.M.Y.T. Production` in the
  bottom-right corner.

The panel line is drawn with an absolute rect instead of the layout: inside GUILayout it
would move along with the content whenever the panel collapses or its content gets shorter.

### Verification

```
Regression      install 28 / over-install 28 / uninstall 28 / reinstall 28
Static check    17 rules, 0 failed
```

---

## v1.0.101

**Uninstall now knows what it owns after a reinstall, the receipt states how many files were
kept, and `bilibili` stops counting as untranslated.**

### Uninstall: it still deletes after an over-install

The old test was "did this file exist before the install" — if it did, the entry was recorded
with an empty hash and uninstall kept it. Installing over an existing install therefore marked
every file as the user's own, so uninstall deleted 0 files and left everything behind while
reporting only "deleted 0 files".

There is now a second test: a path listed in the previous manifest counts as ours. An
over-install no longer records manifest paths as pre-existing, so uninstall deletes them.

The receipt changed too — the command line used to print only the delete count, and now prints
the full summary: how many deleted, how many kept, how many queued for deletion on reboot.

### bilibili is no longer counted as untranslated

It is a platform name, like GitHub, and should not be translated. A self-mapping in `en.txt`
takes the coverage to 1049 / 1049.

### Verification

```
Regression      install 28 / over-install 28 / uninstall 28 / reinstall 28
Receipt         完成：删除 28 个文件
Static check    17 rules, 0 failed
```

---

## v1.0.100

**The installer now ships the English manual; document file names state the language.**

### Installer: one more manual

`MANUAL.md` is now installed into the game folder next to `使用说明.md` — English readers
no longer have to go back to the repository to read it. The install manifest grew from 27
files to 28; uninstall still restores exactly what the manifest lists, and the regression
run installs 28, removes 28, leaving only the game's own files.

### Document renaming: the file name states the language

Not a word of prose changed — only file names. Old links break; replace them
with the new names.

| Document | Chinese edition now | English edition now |
| --- | --- | --- |
| Project overview | `README.md` (unchanged — this is what the repository front page shows) | `README-eng.md` (was `README.en.md`) |
| Manual | `使用说明.md` (unchanged) | `MANUAL.md` (was `使用说明.en.md`) |
| Known issues | `已知问题.md` (was `KNOWN-ISSUES.md`) | `KNOWN-ISSUES.md` (was `KNOWN-ISSUES.en.md`) |
| Engineering notes | `工程笔记.md` (was `ENGINEERING-NOTES.md`) | `ENGINEERING-NOTES.md` (was `ENGINEERING-NOTES.en.md`) |
| Changelog | `更新日志.md` (was `CHANGELOG.md`) | `CHANGELOG.md` (was `CHANGELOG.en.md`) |

The English editions took over the standard names for known issues, engineering
notes and the changelog; the Chinese editions moved to Chinese titles. The
content did not move — only the file name did.

### Also

99 Chinese comment lines inside code blocks of the English documents became English — a
comment is an explanation for the reader, so it gets translated; log tags, game API names
and Chinese file names are quotations and stay. Rule (17) was added to keep it that way.
The three Chinese lines at the end of `LICENSE` became English too.

---

## v1.0.99 — command replies in English, plus three layout fixes

### Command replies: the ones outside `Say(...)`

v1.0.94 wrapped the arguments passed straight to `Say(...)`. But `StateLine()`, `states`, `ecs`,
`parts` and `pix` build a `StringBuilder` first and `Say` it afterwards — everything inside was
missed. In English mode a `state` reply read `scene=TabemiTitle （无 TabemiControl） 强制=OFF`.

Thirty sites covered this round: every label in the state machine / click ownership / anim layer /
ecstasy overview replies, plus the replies of `TabShotPublic`, `ScrollPublic`, `AboutPublic` and
`DumpTabsPublic`.

### Three layout fixes

- **Tab labels fit on one row**: hard-coded at 62 px the English `Fellatio` / `Presets` were
  clipped; with `TabW()` (4 px padding instead of 14) all eight fit, and ten more pixels would push
  the last one off the panel
- **`Hint()` actually wraps**: `wordWrap` was on all along, but a Label without a width constraint
  does not wrap — long English sentences were cut at the right edge. `GUILayout.ExpandWidth(true)`
  made it take effect
- **The preset name field is 210 px wide**: it used to expand and pushed "Save as preset" off the row

### Two new engineering notes

`#43` the three blind spots of the translation (an `L.T` inside `L.T`, a log firing before
`L.Init`, a regex that only knew the capitalised `Log.`), and `#44` layout: buttons that stretch
across the row, and how to watch a shape you cannot see.

### Verification

```
static check   16 rules, 0 failed
coverage       1048 / 1049 (the one left is bilibili)
regression     install 27 / uninstall 27 and fully clean
in game        all eight English tabs captured: no clipped tab labels, hints wrap
signing        3 files Valid + DigiCert timestamp
```

**No tuned value was touched**; `Language` is still `zh`.

---

## v1.0.98 — the last Chinese in runtime logs, plus a rule against layout regressions

### Logs: the class v1.0.94 missed

v1.0.94 wrapped every `Log.LogInfo` in `L.T`, but the pattern it used was `Log\.Log*` — it
**never matched a lowercase `log.Log*`** (the `ILogger log` method parameter). So the three
assembly-check lines in `GameBuild.cs` had never been translated and still printed Chinese.

The second half was subtler: those three lines fire **before `L.Init`**. Even wrapped in `L.T`
the table is not loaded yet, so `L.T` returns the Chinese unchanged. The fix is both things:
wrap them, and move `GameBuild.ReportOnce(Log)` after `L.Init`.

One more of the same shape: `ProbeWhy("没有 Live2D_ModelControl 实例")` — the reason is passed
in as Chinese and translated inside. `ProbeWhy` now does `L.T(why)` and all nine reasons have
translations.

`L.Init`'s own diagnostic text ("English mode: N entries") is English now too; it never went
through `L.T` in the first place.

### Checker: rule (16)

A `GUILayout.Button(text)` without a width expands to fill — v1.0.97 fixed 46 of them by hand,
but the next bare button written would quietly bring the problem back, and it **does not show
up when reading the code** (it looks exactly like a normal button).

So there is a rule now: take each whole `GUILayout.Button(...)` call, and fail it if the span
contains neither `GUILayout.Width(`, `Btn(` nor `BtnText(`. It caught 9 on its first run — 8 of
them were buttons whose label is a variable or a ternary, given a width by hand this round;
the ninth was an example inside a comment, and the rule blanks comments out.

Rule (13) was widened to accept the argument of `ProbeWhy(...)` too, otherwise those nine
translations would be reported as orphans.

### Verification

```
static check   16 rules, 0 failed
coverage       1014 / 1015 (the one left is bilibili)
regression     install 27 / uninstall 27 and fully clean
English run    no Chinese left in the 12 startup log lines (except the product name and game API names)
signing        3 files Valid + DigiCert timestamp
```

**No tuned value was touched**; `Language` is still `zh`.

---

## v1.0.97 — panel layout: buttons no longer stretch to full width

**`GUILayout.Button(text)` without a width expands to fill**, so inside a 540 px panel even a
"Delete" button took the whole row. Buttons are now laid out at their actual text width
(never below 88 px), left aligned.

### The three places

- **46 single-literal buttons with no width**: `Button(L.T("X"))` became `Button(L.T("X"), Btn("X"))`,
  where `Btn` is `GUILayout.Width(BtnW(...))`.
- **The hard-coded 62 px tab width**: English "Fellatio" / "Presets" were clipped to "Fellati…"
  at 62 px. Now measured from the translated text.
- **The 56 px "Expand / Collapse" button**: "Collapse" is wider than 收起, same fix.

### Screens

The panel was captured on the title screen in both languages: buttons compact, no clipped tabs.

### Verification

```
static check   15 rules, 0 failed
regression     install 27 / uninstall 27 and fully clean
signing        3 files Valid + DigiCert timestamp
```

**No tuned value was touched**; `Language` is still `zh`.

---

## v1.0.96 — English product metadata and checker comments

**Metadata and the checker's comments in English; the tail of this round's audit tidied up.**

### Product names in English

The three `.csproj` files carried `<Product>Four Nights at the Burger Shop 数值修改器</Product>`.
That field shows up in Windows Explorer under Properties → Details, so an English user sees it.
All three now read `Four Nights at the Burger Shop Numeric Modifier` (the installer adds `- Installer`).

### The `static-check.py` comments are translated too

Only its output and the 15 rule names had been translated (CI logs are English); the 146 lines
of comments were still Chinese. They are all English now, including the pitfalls behind each
rule. No code changed, and the 15 rules still pass after the edit.

What remains in Chinese is what the code itself needs: the three mode words `吸取` / `索取` / `榨取`,
file names (`使用说明.md`, `数值修改器.exe`), log tags and the `{模式}` placeholder — translating
those would stop the program working.

### Verification

```
static check   15 rules, 0 failed
regression     install 27 / uninstall 27 and fully clean
signing        3 files Valid + DigiCert timestamp
```

**No tuned value was touched**; `Language` is still `zh`.

---

## v1.0.95 — repository hygiene

**Temporary artefacts removed, signing records completed, the uninstall script made bilingual.**

After v1.0.94 shipped, the repository itself got a second sweep. Four stale things turned up —
none of them functional, but each one made what sits in the repository disagree with what was
actually released.

### The four

- **`_orphan.txt` removed from the repository.** It is a temporary list that `static-check.py`
  rewrites on every run, yet it sat in the repository root — so every check dirtied the working
  tree. Output now goes to `_tmp/orphan.txt`, and both are in `.gitignore`.
- **`SIGNINGS.ndjson` went from 32 to 138 records.** The copy in the repository had stopped at
  v1.0.9; the signing records for v1.0.91 through v1.0.94 (12 signings across the plugin, the
  editor and the installer) were missing. It is meant to be an export of the signing ledger and
  had simply not been re-exported for a long time.
- **`卸载还原.ps1` is bilingual.** It is a script users actually double-click and it only
  printed Chinese; it now picks Chinese or English from the system UI language, with both sets
  of comments.
- **README said "41 historical entries", now 42.** Entry 42 was added back in v1.0.92 and the
  README had not caught up.

### Installer rebuilt

`卸载还原.ps1` ships inside the installer payload, so the payload and the installer were rebuilt
and re-signed — the v1.0.94 installer still carried the Chinese-only uninstall script.

### Verification

```
static check   15 rules, 0 failed
regression     install 27 / uninstall 27 and fully clean
signing        3 files Valid + DigiCert timestamp
```

**No tuned value was touched**; `Language` is still `zh`.

### Documentation supplement (not a release)

The English engineering notes and the English `tools/` scripts landed after v1.0.95.
No code changed, so they do not take a version number of their own.

- **`ENGINEERING-NOTES.md` added** — all 42 entries, 5 appendices and 5 S-series entries
  translated. Code blocks and log samples are left as-is (they are the literals people grep
  for). The Chinese version remains authoritative.
- **`tools/` scripts in English** — comments and output of `cfgsnap.sh`, `cfgmerge-check.sh`,
  `drive.sh`, `gcmd.sh`, `gcmd.ps1`, `holdkey.ps1`, `restore-user-cfg.sh`, `tabshot.sh`,
  `watch.sh` and `sync.sh`. The Chinese grep patterns inside them are **deliberately kept**
  (`状态机:`, `索取欲=` and the like are literals of the Chinese log; translating them would
  break the match).
- **Two stale things fixed in the engineering notes** — the table of contents said "40
  numbered entries, 4 appendices, 4 S-series entries" while the file holds 42 / 5 / 5; and two
  tree paths had been eaten into backspace characters by a `\b` escape.
- **`static-check.py` comments are still Chinese** — its output and all 15 rule names have been
  English for a while and CI logs are English; the comments are maintainer notes and were left
  alone this round.

---

## v1.0.94 — runtime-side English

**Beyond the panel: logs, command replies, the installer, the editor, the static checker and CI are English now too.**

Earlier rounds translated what was drawn on the panel. English users also have to paste logs
into an issue, run the installer, and read CI results — none of which live on the panel.
This version aligns all of that.

### Plugin: 426 log and reply literals go through L.T

Every Chinese literal inside `Log.LogInfo` / `LogWarning` / `LogError`, `Say()` (command-channel
replies) and `warn` / `info` (binding verification) is wrapped in `L.T`. 439 new translations,
the table grows from 602 to 997 entries. In Chinese mode `L.T` returns the literal unchanged,
so not a byte of the Chinese logs changed.

### Two "nested L.T" cases had never actually been translated

The `[绝顶骤降]` and `[骤降溯源]` log lines were written as
`L.T("A" + "B" + L.T("C"), args)` — the outer `L.T` receives the concatenated string while the
table stores the segment keys, so it never matched. Rewritten as
`L.T("A" + "B" + "C", args)`, one key now covers the whole line.

### Two escapes turned paths into control characters

Two command replies were written as `cmd\anim.csv` and `cmd\tremor.csv`. In C#, `\a` is a bell
and `\t` is a tab — those log paths had carried an invisible character all along.
Corrected to `\\a` / `\\t`, so a real backslash is printed now.

### Installer and editor: bilingual, following the in-game language switch

Both executables were Chinese-only — translate the plugin all you like, the very first step
still blocks an English user.

New `shared/Locale.cs`, referenced by both projects (112 entries). The language is decided in
three layers: `--lang` on the command line > `Language` in
`<game folder>/BepInEx/config/nesarf.burgershop.modder.cfg` > the system UI language
(Chinese systems get Chinese, everything else English). There is no cfg before the install,
so the system language is the fallback.

### Three pre-existing bugs in the editor

Surfaced while checking the English layout; unrelated to translation:

- **The four buttons had never been added to the window** — `MakeButton` built them and the
  events were wired, but `Controls.Add` was missing. The window showed nothing but sliders
  and the save button could not be clicked.
- **The status line sat behind the scrolling panel** — the panel started at y=78, the status
  line at 88.
- **English is wider than Chinese, so names were clipped** — in English mode the label column
  goes 122 to 150 px, the slider start moves 30 px right, and hint rows size themselves.

### Tooling and CI

All 15 rule messages and the result line of `tools/static-check.py` are English;
the job / step names and every message in `.github/workflows/build.yml` are English too.

### Documentation

- `MANUAL.md` brought up to the same structure as the Chinese manual
- `KNOWN-ISSUES.md` and `CHANGELOG.md` added
- `README-eng.md` brought up to the same structure as the Chinese README
- `ENGINEERING-NOTES.md` opens with an English reading note

### Verification

```
static check   15 rules, 0 failed (release tree)
coverage       997 / 998 (the one left is "bilibili", a product name)
regression     install 27 / uninstall 27 and fully clean / reinstall 27
UI             installer and editor each captured in both languages, item by item
signing        3 files Valid + DigiCert timestamp
```

**No tuned value was touched**; `Language` is still `zh`.

---

## v1.0.93 — runtime-built strings translated

**After the second round, three more batches of text that is "only assembled at runtime" turned up.**

These strings cannot be spotted as Chinese by a static scan — the key `L.T` receives is the whole concatenated string, the table has no row for that exact string, and it falls back to Chinese. Most of them appear in the small blue text (the description lines drawn by `Hint`).

### Batch one: four concatenated hints

- **Absorb · current state** — `"当前场景：" + ChainSlotName() + "，上限 " + …`
- **Demand / Drain status lines** — `"当前：" + DemandCmd("status")`
- **The mode status itself** — what `DemandCmd` returns is `ModeWord() + "模式中 {1} 段 / 共剩余 {0:0.#}s"`
- **The material binding hint in the Riding column** — `"当前绑定：" + (… ? "（无，用手拖的矩形）" : 名字)`

### Batch two: parameter values inside a status string

In the long `demand status` receipt, three of the parameter values themselves were Chinese: `[未生效]`, `(未武装)`, `·闸门关`. The templates had been translated long ago, the values had not, so English mode showed half and half.

### Batch three: 11 more in other files

Item (13) used to scan only `BurgerShopModder.cs`. Once the other `.cs` files in the same directory joined the scan, 7 spots in `GameBuild.cs` (the whole sentence after `Game version:`) and 11 in `PresetStore.cs` (the save / apply / delete receipts for presets) surfaced together — they had **never had a translation**.

While there, the `当前{0}欲 {1:0.#}% · 距叠第 {2} 层还差 {3:0.#}%` line under "Absorb · current state" got a translation too.

### How they were found

Added `tools/_runtime_scan.py`: it takes the first argument of `L.T` / `Hint` / `Sub` / `Section` / `SliderF` / `SliderI` / `AboutRow` and lists every one that is "anything other than a plain literal" (a variable, a concatenation, a ternary, `string.Format`), then each was read by hand.

The scope of static check item (13) also widened to every `.cs` file.

### Verification

In-game screenshots column by column: eight columns, scrolled to the top and to the bottom of each, all small blue text in English (including the `Game version:` line and the long `demand status` receipt). Translation coverage **602 / 603** (the one left out is `bilibili`, a product name, not translated).

## v1.0.92 — English UI round two: filling in the half the first scan could not see

**English UI, round two: filling in the half the first scanner could not see.**

The first round (v1.0.91) translated "the drawing calls that wrap `L.T` directly". This round searched from the other side — grab every string literal that contains Chinese, subtract the ones that fall inside a translation helper's argument span, judge what is left one by one. That turned up seven shapes and 96 new translations in total.

### The seven shapes filled in

- **`Sub()` level-two subsection headers** — this helper had no `L.T` inside it, so all 14 call sites showed Chinese
- **The `_snapHint` status line** — the hint at the bottom of the panel was a bare literal printed straight out, about 25 of them
- **The five severity labels of `SevTag()`** — things like `[蓝·提示]`
- **`ChainSlotName()`** — the on-screen labels such as `骑乘位·常规`
- **`PoseDesc()` and 55 config description templates** — the explanations in the config manager (F1) used to be pure Chinese
- **The return messages of `GameBuild.Summary()` / `PresetStore`** — displayed directly on the panel
- **Chinese baked into format arguments** — such as `"   ← 「全部显示」生效中"`

### Two problems fixed along the way

- **The false "the patch may not have attached" warning in English mode** — the test used to be `verdict.Contains("一致")`; the English string does not contain those two characters, so it always judged a mismatch. Changed to `GameBuild.IsMatch`
- **Clipped text in four places on the system column** — `Recording` was squeezed into `Recor ding`, and a few long buttons lost their tails. `Sub` headers moved out of the horizontal row, long buttons each get a row of their own

### Tools

- **`tools/zh-scan.py` (new)** — a full scan: lexically extract every literal, then subtract the argument spans of the translation helpers. The "the text is stored in a variable first" shape is only visible from this direction
- **Static check item (14) relaxed** — from three control types to every display-type control, and it now takes the whole call by matching parentheses (the old non-greedy match truncated on nested calls and reported already-translated buttons as bare Chinese)
- **Static check item (15) (new)** — the normalised form of the BindP3 description template is what the table keys hold; the comparison in item (13) cannot see them

### Checksums

See the "checksums" section of `README-eng.md`, or `SHA256SUMS.txt`.

## v1.0.91 — full English UI

**Full English UI.** Every sentence a user can see in the plugin now has an English version, 465 in total.

### Coverage

- **Panel** 316: column names, buttons, toggles, slider labels, hint lines, window titles, the bottom status line
- **Config descriptions** 112: the explanations written into `.cfg`, which the mod also displays
- **Self-check and logs** 37: the diagnostic report and the `[drop trace]` trace lines. Users do not normally see them, but in English mode an exported diagnostic report is in their own language

### How it was done

The translation was not done by editing call sites one by one; it is a three-layer structure:

1. **The four drawing helpers wrap `T` internally** — `Section` / `Hint` / `SliderF` / `SliderI`. One change covers nearly every call site, and the rest of the work is only adding rows to the table.
2. **Buttons wrap `L.T` directly**, including the irregular ones: a ternary passed as an argument, a concatenated string, the copy button that reads from the `TabNames` array.
3. **`string.Format` replaced by the `L.T(fmt, args)` overload** — translate the template first, then fill in the arguments, so numbers never get translated.

`L.T("中文原文")` looks the table up; a hit gives English, a miss hands the Chinese back unchanged. So "half translated" is a usable normal state rather than an intermediate state that must not be touched.

### Switching

At the very front of the system column, two buttons, `中文` / `English`, Chinese by default, and switching needs no restart.

One limitation: config descriptions are bound at startup, so after switching the panel changes at once, but the description comments already written into `.cfg` only update on the next start.

### Layout problems fixed along the way

English is longer than Chinese, so a few hard-coded widths clipped the text or wrapped it:

- The "save as preset" button in the preset column is fixed at 90px, and `Save as preset` was clipped to `Save as prese`
- `Feedback email` in the about column was split over two lines inside 74px
- `Copied from:` in the Fellatio column was wrapped the same way

Added two helpers, `BtnW` / `LabelW`, that compute width from the actual layout. Hard-coded widths show no problem at all with only one language; add a second language and they all surface.

### Three items added to the static check

- **Item 13**: every Chinese row in the table must have a matching `L.T` call in the source. Change one character of the Chinese and that row can never match again, while the fallback mechanism quietly keeps showing Chinese.
- **Item 14**: no bare Chinese literals in panel controls. Item 13 checks "can every key in the table be matched to the source", which cannot catch "a new line of Chinese was written into the source without wrapping `L.T`" — the copy button was missed exactly that way.
- The key extraction in item 13 changed to parenthesis matching, so it recognises compile-time merged concatenations such as `L.T("A" + "B")`.

### Known

The 37 self-check / log strings stay Chinese in Chinese mode too, which is expected — they follow the language setting, they just do not appear on the panel.

---

## v1.0.9 — install bug fix, source sweep, documentation

Fixed one install bug reported by a user, plus a handful of small problems found while sweeping the source, and a batch of documentation additions.

### Code

- **Fix issue #1: the installer mistook itself for the game** — besides the exact comparison, `GameRunning()` had a loose `ProcessName.IndexOf("Burger")` match. But the installer is called `BurgerShopModder-Installer` and the mod `BurgerShopModder-Trainer`, both containing `Burger`. So the installer matched the moment it opened, and clicking install always popped "the game is running, please close it first". Changed to exclude the current process and compare only the exact game process name. These two exe names were settled in the round that renamed the assets; before that they were `汉堡店修改器-安装程序.exe`, and a Chinese process name contains no Burger — so this was a regression brought by that rename.

- **The version number in the diagnostic export now uses the constant** — the header of the "full self-check" export had always printed a hard-coded `1.0.0`, while the constant `PluginVersion` had long been 1.0.8
- **The system column is now an explicit `case 5`** — it used to land on `default`, so an out-of-range `_tab` would silently enter the system column too; `default` now returns to the player column
- **Removed the unused field `_hitRectDbg`** — declared, never referenced

### Documentation

- **New English usage guide** (`MANUAL.md`, 347 lines). The 1479 lines were not translated word for word: tables were translated row by row, the long "why it is designed this way" passages were condensed to a sentence or two, and the top states that "the in-game panel is still Chinese; what you get here are the English names for reference". Both guides have a language switch at the top
- **New English README** (`README-eng.md`, 190 lines), with a language switch at the top of both READMEs. Not a word-for-word translation; rearranged around what an English reader needs: how to install, what it requires, why it gets flagged, how to verify the files
- **Merged the duplicate `使用说明.md`** — there was one in the repository root and one in `dist/`, identical in content, kept in sync by hand with `tools/sync.sh`. Now only the root copy exists, and both packaging and CI read it
- **"six columns" changed to "eight columns" in the README and Description** — v1.0.4 added the preset and about columns but three places still said six. The wording now distinguishes "the first six columns are by pose, the last two are tools and information", otherwise a reader would think two more poses had been added
- **README "feature overview" gained the main features and the design trade-offs** — it used to describe only the column structure and the three parameter sets and mention none of the core mechanics
- The repository gained the Chinese alias「汉堡店的四个夜晚」and the naming origin from that Big Smoke order

### Issue status

- **Issue 7** (Sit's demand mode causing abnormal ecstasy changes) confirmed fine by the user's own testing, moved out of `KNOWN-ISSUES`
- **Issue S9** (the Manman hit area may leave the screen) likewise confirmed fine. It was recorded only in `KNOWN-ISSUES`, not in the engineering notes, so the body was moved there first and then deleted
- **Issue 5** (features with zero live verification) changed to "awaiting feedback" — the features are usable, but usage is not enough

### Re-release: repository state corrected

This version was released twice. After the first release, sweeping the project showed that **the code tag v1.0.9 pointed at in the repository was still v1.0.8**.

- Five places in the source still said 1.0.8: `[BepInPlugin]`, `PluginVersion`, `Installer.Version`, the `<Version>` of the three `.csproj` files
- The three artifacts in `dist/` were v1.0.8 as well
- The three SHA256 values in the README followed the old files

The files in the online release were correct (the hand-signed, hand-uploaded copy); what was wrong was this side of the repository, and the three numbers in the README that people check against — downloading v1.0.9 and computing them found all three mismatched.

The root cause was `tools/sync.sh`. It used "one level above the script's own directory" as the working copy, and "working copy/../burger-shop-publish" as the publish copy. But it sat in both trees — run from the publish copy, the two variables resolved to the same directory, so every diff compared equal, the script printed a page of "same" and finally "0 files in total", and it looked like a successful sync. It now works out which tree it is in from the directory name, and stops with an error when it cannot compute two distinct trees.

Other things fixed along the way:

- The sync list gained `GameBuild.cs`, `PresetStore.cs`, the two exes in `dist/` and `卸载还原.ps1`; the four items under `installer/` changed from "review the diff by hand" to automatic sync
- `make_payload.ps1` in the publish copy still pointed at the long-deleted `dist/使用说明.md`, so packaging there was bound to break
- `dist/BurgerShopModder.dll` (an old artifact from before the rename) removed from the repository; `installer/payload.zip` is a build intermediate of the installer, removed from the repository and added to `.gitignore`
- `SIGNINGS.ndjson` stopped at v1.0.2; the 27 entries for v1.0.3 through v1.0.9 added
- Two static check items added: (11) the six version numbers in the source must agree, (12) the three artifacts in `dist/` must carry the same version. Item (12) is a coarse check — the version resource always lives in the PE as UTF-16, so not finding it means that artifact was built from another version

---

## v1.0.8 — assembly renamed

**The plugin's assembly name changed. No functional change.**

### The new assembly name

```
2×9+9L+6[ED]+7+2×45→1[C]+LS
```

This is the compact notation for Big Smoke's order in GTA San Andreas:

> I'll have two number 9s, a number 9 large, a number 6 with extra dip,
> a number 7, two number 45s, one with cheese, and a large soda.

Two number 9s, one number 9 large, one number 6 with extra dip, one number 7, two number 45s one of them with cheese, and a large soda.

Once installed into `BepInEx/plugins/` this is the file name. **The downloadable Release asset is still called `BurgerShopModder.dll`** (readable); BepInEx identifies plugins by reflecting over the plugin attributes, and the file name does not affect loading.

### Knock-on changes this name brought

The **square brackets** in it are a wildcard character class in PowerShell's `-Path`, which makes the path silently unfindable. Therefore:

- `make_payload.ps1`, `sync.sh` and CI were changed to build the file name into a variable and use `-LiteralPath`
- The mapping table between README hashes and dist files in the static check changed with it
- The install path in the usage guide and the plugin section heading in the README changed with it

### Asset names use another spelling

The three asset file names on Releases **differ from the assembly name**, on purpose:

| Location | Name | Why |
| --- | --- | --- |
| Releases asset | `18-9L-6_ED-7-45-45_C-LS-*` | asset names may only hold ASCII; single quotes get turned into dots by GitHub |
| Installed into plugins | the string with multiplication signs and brackets | no such limits, so it can express the meaning in full |

`18` is how two number 9s multiply, `_ED` is extra dip, `_C` is cheese — two notations for the same order.

Two rules established by experiment: **single quotes** become dots on upload (`6.ED` looks like an extension), and **square brackets** break `gh`'s glob parsing so the upload does not happen at all.

### New: leftovers from older versions are cleaned up at install time

After the assembly rename, people upgrading from an older version still have the old `BurgerShopModder.dll` in `plugins` — **two plugins with the same GUID present at once, and BepInEx's behaviour is undefined**.

The installer now checks for it and removes it before unpacking. The criterion is whether the file contains our GUID string (string constants live in the `#US` heap as UTF-16), not the file name alone — a user may have copied something else in there by hand. Before deleting it, it is renamed to `.old`, so a wrong call can still be undone.

The cleanup happens **before unpacking**, not after installing: otherwise a failure halfway leaves two plugins present at once.

### Install

Regression: installs 26 files, install / uninstall / reinstall all exit code 0. After installing there is only one file in `plugins`.

---

## v1.0.7 — about-tab repository URL corrected

**No functional change.** Only the repository URL in the panel's "about" column was corrected.

After the previous version the repository was renamed once (`BurgerShop-FourNights-Mod`), the motivation being search ranking, but the direction was wrong — `FourNightsAtTheBurgerShop` in `FourNightsAtTheBurgerShop-GameTrainer` is **the game's own name** (Four Nights At The Burger Shop with the spaces removed), and reordering the words of a game's name for ranking is not appropriate. The name has been changed back.

The Chinese alias「汉堡店的四个夜晚」is written into the README and the repository description — search engines index page content, the name cannot hold Chinese characters, and in the body it matches just as well.

Regression: installs 26 files, install / uninstall / reinstall all exit code 0.

---

## v1.0.6 — game build verification

Added "game build verification". **No functional change**; it only lets the plugin tell the user whether the version is right.

### New: game build verification

This game **has no version number** — the exe's `FileVersion` holds the Unity version (2022.1.24f1), and `app.info` has only the vendor name and the title. So a user cannot say "I am on version 1.2.3", while whether the patch attaches at all depends entirely on whether the method names and signatures in the assembly have changed.

At startup the plugin now reads
`<game directory>/<exe name>_Data/Managed/Assembly-CSharp.dll`, computes its SHA256 and compares it with the copy from development time.

The verdict is written in two places:

- **Log**: search for「程序集核对」
- **Panel**: the first line of "System → forensics / self-check"; on a mismatch an extra button, "see details (assembly fingerprint)", appears

**Report only, never block** — a different version is not necessarily broken, and a hard block turns "might work" into "definitely does not work".

Two implementation details:

- The dll is opened with `FileShare.ReadWrite` — the Mono runtime has it mapped, so default shared read very likely fails to open it, and the check would then always report "not found", which is worse than having no check
- **"Not found" and "mismatch" are reported separately** — failing to check is not the same as not matching

### Documentation

The README gained a "supported game versions" section: it gives the engine version and the assembly fingerprint, explains why a fingerprint rather than a version number, and what a version mismatch looks like.

Regression: installs 26 files, install / uninstall / reinstall all exit code 0.

---

## v1.0.5 — invocation warning fix

Fixed a call warning that had been hanging around for a long time. **No functional change**; what changed is one internal check and its logging.

### Fix: two call warnings

Occasionally seen in the log:

```
[Warning] 调用 HPGaugeChangePercent 失败：Exception has been thrown by the target of an invocation.
[Warning] 调用 EcstasyGaugeChangePercent 失败：Exception has been thrown by the target of an invocation.
```

(the message reads: calling HPGaugeChangePercent failed: Exception has been thrown by the target of an invocation.)

**The root cause is not "the call timing is wrong"**; two things overlap:

1. The first line of `InvokeFloat` is `if (obj == null) return;`, and `obj` is typed `object` — that is a **reference equality** test, which bypasses the `==` overloaded on `UnityEngine.Object`. After a Unity object is destroyed the C# reference **is not null**, so the cached `player` passes that line after a scene change and then blows up inside `Invoke`
2. `TargetInvocationException` wraps the real cause, and the log recorded only the outer message — **that is why it stayed broken so long: not hard to fix, the log swallowed the clue**

**The fix**: add a guard, `obj is UnityEngine.Object uo && uo == null`; dig the inner exception out and log it (type + message + stack + object type + arguments), detailing each method only once so the log is not flooded.

**What could not be verified**: these two warnings are **occasional**. One round after the fix did not show them again, but not reproducing them once does not mean they will never recur. What is confirmed is that the guard takes effect and the normal call path is not broken.

### Documentation

Issues 3 and 16 each gained a note: **it may not trigger deterministically**, and is hard to reproduce reliably; the possibility that **the game's own source quality is poor** should also be considered.

Regression: installs 27 files, install / uninstall / reinstall all exit code 0.

---

## v1.0.4 — config presets, about column, NSFW notice

Added configuration presets, and made "about" a column of its own. The repository is now also explicitly marked NSFW.

### New: configuration presets

The eighth column, "presets". Store all current settings as a named snapshot and switch back to it whenever you like.

- A name field plus "save as preset"; each row of the list has apply / overwrite / delete
- Storage location: `<game directory>/BepInEx/config/nesarf.burgershop.modder.presets/`
- **A generic snapshot, no per-parameter roster** — `ConfigDefinitions` is stored and read as a whole, so parameters added later join presets automatically
- **Always back up before overwriting** — "apply" overwrites every setting, so a timestamped backup is written first and its file name shown in the hint. This comes from an accident in this project: early tuning of the defaults overwrote a user's thirty-odd tuned parameters with the code defaults
- Round trip verified in practice: value 20 → save preset → change to 77 → apply preset → back to 20, and the backup was generated as expected

### New: the "about" column

The seventh column. Repository URL, bilibili profile, feedback email, each with "open" and "copy".

The email keeps copy only: `mailto:` pops an "choose an app" dialog in some environments, or does nothing at all, and a button that does nothing when clicked is more confusing than not having the button.

### Repository explicitly marked NSFW

A warning block at the top of the README, the repository Description starting with "18+ ·", and `nsfw` / `adult` / `18-plus` added to Topics.

### Corrections

- The preset list listed backup files as presets too; changed to "anything containing a dot is not a preset"
- Eight columns did not fit, the eighth was pushed out of the visible area; column width 66 → 62
- `plugin/BurgerShopModder.csproj` hard-coded `<Version>1.0.0</Version>`, so the DLL's file version stayed at 1.0.0.0

Regression: installs 27 files, install / uninstall / reinstall all exit code 0.

---

## v1.0.3 — button placement fix

Small appearance fixes, **no effect on function**.

- **Two buttons, "trigger tremor manually" and "this run's state", were in the wrong place** — they belong to "tremor" but sat under the "absorb" subsection. Moved into the "ecstasy tremor" subsection
- **The "absorb" subsection renamed to "absorb · current state"** — it holds only two read-only rows, the chain drain state and the absorb rate, and the old name was too broad

### Internal

- Static check item (10) added: verify the SHA256 values in the README against the actual files in `dist/`
- Later that item was changed from a hard failure to a **reminder** — the hashes in the README describe "the released version", while `dist/` holds build output, so a difference after a code change is normal
- The signing record `SIGNINGS.ndjson` added to the repository (redacted: local paths removed)

---

## v1.0.2 — emergency installer fix

**Emergency fix: the installer could not install.**

### What was fixed

**One, BackgroundWorker did not declare progress reporting**

```
此 BackgroundWorker 声明它不报告进度。
请修改 WorkerReportsProgress 以声明它报告进度。
```

(the message reads: this BackgroundWorker declares that it does not report progress. Please change WorkerReportsProgress to declare that it does report progress.)

Both the install and the uninstall path had this problem.

**Two, directory entries in the zip were created as files**

After fixing the first one, the install broke again at 7%:

```
安装失败：未能找到路径"…\BepInEx\config\"的一部分
```

(the message reads: install failed: could not find a part of the path "…\BepInEx\config\".)

### Why both were missed

Before release only "it compiles + the resources are embedded" was verified; **the installer was never actually run once**. After this version a full regression was added: install / uninstall / reinstall, all three paths.

---

## v1.0.1 — everything after v1.0.0

Every change since v1.0.0. The focus of this version is not new features but **turning the invisible problems into visible ones**.

### New features

- **Burger-making countdown adjustment** — per-order duration and countdown speed (0 = frozen, take your time)
- **Automatic config migration** — upgrading from an older version no longer silently loses tuned parameters. At startup the config version is checked, and on an old format it backs up, moves values and logs. One migration moved 105 keys in testing

### New ways to check

- **Game binding layer** — turns "which class does the method belong to" into a verifiable table. Getting the class wrong is a silent failure in Harmony; it now becomes a warning in the startup log
- **Static consistency check** (`tools/static-check.py`, 9 items) — checks whether a config entry exists in the panel / the `set` command / the manual; whether patched methods collide by name; whether local paths are present; whether decorative symbols are present
- **CI** (`.github/workflows/build.yml`) — runs the safety valve, artifact integrity and the static check on every push; builds a Release automatically when a tag is pushed
- **Screenshot verification chain** (`tools/tabshot.sh`) — column switching and the screenshot happen in the same frame, the panel rectangle comes from the plugin and the crop is exact

### Fixes

- **The mode name in the middle of the screen always showed "Demand"** — three hard-coded places, and the Fellatio / Riding columns showed it too. Changed to determine the pose when the mode is entered, so changing pose mid-mode does not display the wrong name
- **The Manman hit area could leave the screen entirely** — a rectangle with a negative y was observed. Added two gates: degenerate detection and screen intersection
- **The same setting appeared as two sliders on the panel** — the chain drain cap was drawn once in the tremor section and once per column
- **Panel readability** — the default skin is too transparent, and labels were nearly unreadable when the game scene showed through; an opaque background was added
- The subsection structure of the six columns unified (`Section` / `Sub` / `Hint` / `Rule`)

### Internal cleanup

- `DrawDemandSection` split up from 296 lines, the Riding-only parts extracted into `DrawSitExtras`, the Rear-only parts into `DrawOsiriExtras`, both called from the same place, so the structure is symmetric
- Decorative and judgement symbols all removed (circle check marks, cross marks, warning triangles, circled numbers and so on), and enforced as CI item (9)
- Hard-coded paths in `installer/` made derivable (the script's own location / `tools/gamepath.txt`)
- Documentation tightened: `KNOWN-ISSUES` holds only unresolved items, historical entries live in `ENGINEERING-NOTES`
- Temporary files no longer write to the C drive (an in-repository `_tmp` instead, overridable by an environment variable)

### Known

See [`KNOWN-ISSUES.md`](KNOWN-ISSUES.md) (6 items).
One of them is "features with zero live verification" — a batch of features was written and never ran in real play.

---

## v1.0.0 — first public release

### Features

- **Six-column panel**: player / Fellatio / Rear / Riding / outfit / system
- **Three parameter sets by pose**: 54 parameters × 3 = 162 independent keys (`_Fella` / `_Osiri` / `_Sit`)
- **Demand / Drain modes**: spank or click to build urge → stack layers → longer duration + more attack power + faster animation
- **Afterglow**: a tail of chain drain after the mode ends, "lower base speed, each one lasts longer"
- **Binding kiss**: entered automatically, prevents the window from decaying, three independent speed controls
- **Ecstasy tremor / adaptation**: decaying sine wave + the health bonus must be paid back within the adaptation window
- **Self-built hit area** `HitArea_Manman_By_Plugins`: the model has no such part, the plugin works out the rectangle itself
- **Installer**: single file, precise uninstall from a manifest, silent install on the command line

### Diagnostics

- An in-game **file-based command channel** (never touches the keyboard or mouse driving the game)
- `xcheck` — **23 runtime state invariants**
- Diagnostic commands: `states` / `manman` / `demand status` / `urgeaudit` / `animlog` and others
- An activity recorder, config snapshot and restore, logic cross-checks

### Burger-making countdown adjustment

- `BurgerTimeAll`: per-order make duration (0 = the original 10 seconds)
- `BurgerTimeSpeed`: countdown speed (100 = normal, 50 = half speed, 0 = frozen)
- The panel is in the "player" column, with three shortcuts: original / frozen / relaxed

It hooks the **prefix** of `MenuControl.Timing`, because the game decrements first and tests for zero second.

### Config schema-isation (part one)

The 54 hand-written branches of the `set` command became a **generic path** (through the `_p3ByName` index):

- **A new per-pose parameter is supported by the `set` command automatically**, no need to edit the switch again
- All three types covered (float / int / bool)
- Verified in practice: `set DemandAttBonus` / `set DemandEnabled 42` / `set AfterglowPerSyasei` all went through

### Config migration

Upgrading from an older version **migrates automatically** (the old version had "one global set of keys", this version has "three sets by pose"):

- At startup `ConfigVersion` is checked, and an old config is moved automatically
- **Moved only when all three copies are still at their defaults** — parameters already tuned are never overwritten
- The original config is backed up as `*.bak-before-v1`
- The log lists which keys were moved

Verified: **105 keys** migrated successfully in one pass.

### Fixes in this version (34 items)

- Demand urge accumulated by attacks did not trigger the second and later stacks (#1)
- The merge path of concurrent config writes was not cleanly verified (#2)
- `xcheck` invariants did not cover the new state (#4)
- Sit mode had no convenient place to accumulate drain urge by hand (#6)
- Sit could not trigger chain drain, and therefore could not trigger afterglow (#8)
- Manually entering afterglow did not work (#9)
- Demand mode lasting too long blocked the seated entry indefinitely (#10)
- The chain drain cap split into four sets (a feature change, not a defect) (#11)
- Afterglow could only be triggered by activity inside the demand / drain modes (an invariant) (#12)
- Chain drain was terminated early for no reason (Riding) (#13)
- Seated reaching its mark pushed aside a demand mode in progress (#15)
- The panel changed the "current pose" copy rather than the copy of the column you were looking at (#17)
- Refresh the duration once the stacks are full (a new feature) (#18)
- [experimental] clickable-area highlight (#19)
- Manman area: the Cubism route did not work out, changed to two legs, "material binding + drag by hand" (#20)
- Material binding listed only HitArea*, so no useful material could actually be picked (completed) (#21)
- The manual completed (96 parameters + six new concepts) (#22)
- The remaining 31 parameters were also made three sets by pose (with a rescue of a user's tuning along the way) (#23)
- HitArea_Manman was wired only to the "touch" path, and a mouse click never went through it (#24)
- HitArea_Manman could not stand in for HitArea_Head_Sit (the functions would cross) (#25)
- HitArea_Manman should be symmetric with "spank": raise drain urge + give the seated motion a speed impulse (#26)
- Seated drain urge reaching full jumped to Osiri (three symptoms, one root cause) (#27)
- There appeared to be "two Manman areas" (one self-built, one apparently from the model) (#28)
- Binding kiss needed **its own** speed control (entering the kiss is not the same as triggering chain drain) (#29)
- HitArea_Manman finally has empirical evidence (and the diagnostic command fixed along the way) (#30)
- HitArea_Manman_By_Plugins: renamed + visualisation unified with the other HitAreas (#31)
- The last three parameters brought into the three-set system + item 18 verified (#32)
- xcheck invariants extended to the new state (#4) (#34)
- Seated lock + Fellatio-related items removed from the Riding column + log tags named by pose (#35)
- Seated lock: the exit paths verified as "fully covered" (#36)
- The game got laggy: per-frame reflection and vertex scanning (now cached) (#37)
- Binding kiss bridge audit + three gaps + animations "played directly on the layer" could not be sped up (#38)
- Wording unified across the three columns: description templates swap words by column (#39)
- Sudden-drop tracing log + three more sections in the manual (#40)

---
