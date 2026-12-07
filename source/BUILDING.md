# Building 616WARE

## Requirements

- Windows 10 or 11, x64
- .NET Framework 4.x — `csc.exe` is taken from
  `C:\Windows\Microsoft.NET\Framework64\v4.0.30319`
- The following DLLs beside `build.ps1` (third-party, not in this repo):
  - `Microsoft.Web.WebView2.Core.dll`
  - `Microsoft.Web.WebView2.Wpf.dll`
  - `WebView2Loader.dll`
  - `MoonSharp.Interpreter.dll`
- For the kernel driver only: Visual Studio Build Tools with the WDK
  (`Windows Kits\10\Include\<ver>\km\ntddk.h`)

## Build the panel

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -OutputName 616WARE.exe
```

That is the whole build. `csc` compiles every `.cs` file in one pass and writes a
single `winexe`; there is no project file, no MSBuild, no NuGet restore.

Close any running copy first or `csc` fails with `CS0016` on the output file.

## Build the kernel driver

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\kernel\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\kernel\sign.ps1
```

`build.ps1` picks the newest installed SDK that actually ships `km\ntddk.h`, compiles
`616ware.c` to `616ware.sys`, and `sign.ps1` self-signs it into `LocalMachine\My`.
The driver only loads with test signing enabled, which Windows refuses while Secure
Boot is on. `setup.ps1` does build, sign, testsigning, install and start in one
elevated pass.

Without the driver the panel falls back to `NtReadVirtualMemory` automatically.

## Runtime layout

The exe reads these from its own folder:

```
616WARE.exe
ui.html
fonts\inter-latin.woff2
fonts\space-grotesk-latin.woff2
Microsoft.Web.WebView2.Core.dll
Microsoft.Web.WebView2.Wpf.dll
WebView2Loader.dll
MoonSharp.Interpreter.dll
616ware.sys          (optional)
```

`offsets.json` and `offsets.version` are created on first run.

`ui.html` is served to WebView2 through a virtual host mapping
(`https://616ware.local/`) pointed at the exe's directory. Editing `ui.html` needs
no rebuild — the exe wipes the WebView2 cache when the file's timestamp changes.

## Tests

Each flag writes a report beside the exe and exits.

```
--self-test        math, projection, settings bounds, Lua bridge, config round-trip
--web-test          setting count, panel count, overflow, font load, native bridge
--menu-test         hotkey hide / debounce / reopen lifecycle
--transport-test    NtReadVirtualMemory against a live process
--offsets-test      offset refresh, cold and cached
--kernel-test       driver image, device, bind
--lighting-test     lighting writes (needs a game session)
--camera-test       camera writes (needs a game session)
--launcher-shot     renders the transport chooser to launcher.png
```

## Layout

| file | contents |
|---|---|
| `App.cs` | entry point, test harnesses, argument routing |
| `WebHost.cs` | window, region, WebView2 host, native message bridge, timers |
| `ui.html` | the entire interface: markup, CSS, JS |
| `Engine.cs` | settings model, `Memory` transport, normalize |
| `Engine.Core.cs` | attach, disconnect, entity tracking |
| `Engine.Sample.cs` | per-frame entity sampling |
| `Engine.Aim.cs` | aim assist |
| `Engine.Silent.cs` | silent redirect |
| `Engine.Extra.cs` | lighting, camera, movement, void, exploits |
| `Engine.Tung.cs` | Tung solver dependency |
| `Offsets.cs` | runtime offset table and the offsets.imtheo.lol refresh |
| `Kernel.cs` | driver install, attach, IOCTLs, Secure Boot detection |
| `Launcher.cs` | the transport chooser shown before the panel |
| `Native.cs` | P/Invoke |
| `Lua.cs` | Lua bridge |
| `Art.cs` | preview renderer |
| `kernel\616ware.c` | WDM driver, `\Device\616ware`, four IOCTLs |
| `supplied-offsets-dec05.hpp` | reference dump the compiled defaults came from |
