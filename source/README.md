# 616WARE — self-updating offsets

## December 7, 2026 — eleventh pass (the offset table)

Every structural offset the engine reads now comes from a table that refreshes itself against
`offsets.imtheo.lol` at startup, so a Roblox update no longer means a rebuild.

### How the refresh works

```
GET /roblox/version   ->  version-a6be0dc9d0dd480e        (24 bytes)
cached == live ?  ->  use offsets.json already on disk
otherwise         ->  GET /offsets.json, overwrite cache, use it
```

- Transport is WinHTTP via P/Invoke — `winhttp.dll`, no third-party HTTP dependency.
- `offsets.version` and `offsets.json` live beside the exe. First run downloads 8,203 bytes;
  every run after that costs one 24-byte request.
- The fetch is started in `Main` **before** WPF and WebView2 come up, so its TLS handshake
  overlaps with window creation instead of sitting in front of it. `WebHost` joins it with a
  5 s ceiling and keeps going on timeout.
- Any failure — offline, DNS, HTTP error, malformed JSON — leaves the compiled defaults in
  place and records why in `Off.Status`. Nothing throws into the caller.

### What is table-driven now

`Offsets.cs` exposes an `Off` static per offset, backed by the dump's namespace/field pair,
with the compiled value as the fallback:

| `Off` field | Dump key | Compiled |
|---|---|---|
| `Primitive` | `BasePart.Primitive` | `0x178` |
| `PrimitivePosition` | `Primitive.Position` | `0xD4` |
| `PrimitiveSize` | `Primitive.Size` | `0x1C4` |
| `PrimitiveVelocity` | `Primitive.AssemblyLinearVelocity` | `0xE0` |
| `Name` | `Instance.NameContainer` | `0x68` |
| `ChildrenStart` | `Instance.ChildrenStart` | `0x70` |
| `ClassDescriptor` | `Instance.ClassDescriptor` | `0x18` |
| `FieldOfView` | `Camera.FieldOfView` | `0x128` |
| `LocalPlayer` | `Player.LocalPlayer` | `0x118` |
| `CurrentCamera` | `Workspace.CurrentCamera` | `0x4A8` |
| `HumanoidHealth` | `Humanoid.Health` | `0x184` |
| `HumanoidMaxHealth` | `Humanoid.MaxHealth` | `0x1A0` |
| `HumanoidWalkspeed` | `Humanoid.Walkspeed` | `0x1C8` |
| `HumanoidJumpPower` | `Humanoid.JumpPower` | `0x19C` |
| `HumanoidHipHeight` | `Humanoid.HipHeight` | `0x1B8` |

92 call sites across `Engine*.cs` read `Off.*` instead of a literal. A dump that reports `0`
for a field means "not found in this build", so `Pick` keeps the compiled default rather than
reading through offset zero.

### The bug the first run found

The status-code query used `0x20000002` — `WINHTTP_QUERY_STATUS_CODE` is **19**, not 2, so the
flag word is `0x20000013`. With the wrong value every request reported *"Status query failed"*
and the table silently stayed on compiled defaults. Corrected, and `--offsets-test` now prints
the resolved values plus the download state:

```
status: downloaded version-a6be0dc9d0dd480e
count: 394
fresh: True
elapsed ms: 1241
BasePart.Primitive: 0x178
Primitive.Position: 0xD4
cache files: True,True
```

Second run: `status: cached`, `fresh: False`, `elapsed ms: 589`.

### Visible in the panel

The footer carries a chip beside the connection state — **emerald `394 off`** when the dump for
the installed client is loaded, dim **`compiled`** when it is not. Hovering shows the client
version and whether it came from cache or a download. On the launch that actually downloaded,
a toast reads *"Offsets refreshed · version-…"* once.

### Two layout corrections

- The chip first went into the header, next to the mode pill. At 880 px that squeezed the
  search box to 157 px and clipped its placeholder, so the chip moved to the footer where the
  other runtime numbers live. Search placeholder shortened to *"Search settings"*.
- `--menu-test` was flaky for a real reason: WPF publishes `IsVisible` a dispatcher turn after
  `Show()`, and the test sampled it once. It now polls for up to 3 s and writes a timeline of
  every toggle, so a failure names the step instead of printing `FAIL: menu lifecycle.`

### Verification

`--self-test` PASS · `--web-test` 348 settings / 341 `opt.*` / 13 panels, no overflow ·
`--menu-test` PASS three consecutive runs · `--transport-test` PASS · `--offsets-test` PASS
both cold and cached · `--kernel-test` reports the image present and the service absent, which
is correct on a Secure Boot machine.

---

## December 7, 2026 — tenth pass (the chooser)

### A small window first

The exe no longer opens straight into the panel. It opens a 452 × 318 borderless window —
rounded, dark, draggable — that asks which transport to use:

```
616WARE  EXTERNAL
Choose a transport

  ● KERNEL     MmCopyVirtualMemory — needs an elevated install
  ● USERMODE   NtReadVirtualMemory — no driver, always works

Esc to cancel  ·  drag to move
```

- The KERNEL card carries the live reason when it is not usable — *"Secure Boot is on — the
  driver cannot load"* or *"driver image missing"* — and greys itself out instead of letting
  you pick a transport that cannot work.
- Click, or press `1` / `2`. `Esc` exits without opening the panel.
- Whichever card is picked becomes `--kernel-mode` or `--usermode` and is handed to the panel,
  where it overrides whatever the saved config said. The header pill then shows the same
  answer the memory layer is using.

### A real bug the chooser exposed

`ShutdownMode = OnMainWindowClose` makes the first window the application's main window. The
chooser would have become that window, and closing it would have shut the whole app down
before the panel ever ran. The mode is parked on `OnExplicitShutdown` for the duration of the
chooser and restored afterwards.

### menu-test was flaky, not broken

`--menu-test` passed on an idle box and failed with the game running: it asserted
`!overlay.IsVisible`, and the saved config had ESP armed, so the overlay was legitimately up.
It now switches ESP off for the run and guarantees the window is visible before the first
hotkey, and the failure message prints every boolean instead of `FAIL: menu lifecycle.`

### Verification

Launcher rendered to `launcher.png` through `--launcher-shot` (no message loop) and inspected.
`--web-test` 348 settings / 341 `opt.*` / 13 panels, no overflow. `--self-test`,
`--menu-test`, `--transport-test` pass. `--kernel-test` reports the driver image present and
the service absent, which is correct here.

---

## December 7, 2026 — ninth pass (no-driver transport)

### The constraint

Secure Boot is on and the machine will not boot with it off, so test signing cannot be
enabled, so a self-signed kernel image can never load. That is firmware policy, not a bug in
the driver. The kernel bridge stays in the build and works the moment it runs on a machine
that allows it — but it is not the transport on this box.

### What replaces it

**Direct ntdll reads.** `kernel32!ReadProcessMemory` is a thin wrapper over
`NtReadVirtualMemory`, and it is the *wrapper* that protections hook. The panel now calls the
ntdll export itself:

- `NtOpenProcess` with `PROCESS_VM_READ` (0x10) instead of `OpenProcess(0x1010)`.
- `NtReadVirtualMemory` instead of `ReadProcessMemory`.
- `NtWriteVirtualMemory` instead of `WriteProcessMemory`, on a separate handle opened only
  when a write is actually requested.

`Memory` picks the transport at construction: kernel bridge if live, then ntdll, then the
kernel32 wrapper. Any failure falls through to the next one, so a protected process degrades
instead of dying.

- **Settings → Performance → Direct ntdll reads** — on by default.
- **Kernel tab → Active transport** — shows which one is actually in use:
  `kernel: MmCopyVirtualMemory` / `ntdll: NtReadVirtualMemory` / `win32: ReadProcessMemory`.

### Proof

New `--transport-test` opens its own process through ntdll, reads its own PE header and a
64-byte block, and checks the bytes:

```
pid: 11980
image base: 0xEF0000
NtOpenProcess: handle 0x304
NtReadVirtualMemory: ok bytes=2 magic=MZ
result: PASS ntdll transport reads real memory
bulk read 64: ok
```

---

## December 7, 2026 — eighth pass (the sign step)

### Two bugs in the sign path

1. **`signtool` looked in the wrong store.** `New-SelfSignedCertificate` writes to
   `LocalMachine\My`; `signtool /s My` without `/sm` reads `CurrentUser\My`. The
   certificate was created and then never found, which is exactly the
   `No certificates were found that met all the given criteria` you saw. Fixed with
   `/sm /s My` and selection by **thumbprint** instead of by name, so the lookup is
   deterministic even with several certificates carrying the same subject.
2. **`setup.ps1` carried on after a failed sign** and installed the unsigned image anyway,
   which is what produced **error 577**. It now stops on a non-zero sign exit and installs
   nothing.

It also verifies the result with `Get-AuthenticodeSignature` before and after trusting the
certificate, and prints the status.

### Order of operations now

```
setup.ps1
  → elevate if needed
  → report Secure Boot + testsigning
  → build the driver if missing
  → sign  (abort here if it fails)
  → Secure Boot on?  → explain, exit, install nothing
  → testsigning off? → enable, ask for a reboot, exit
  → install + start the service
```

### The wall that is not mine

**Secure Boot is enabled on this machine.** Windows protects the `testsigning` element under
Secure Boot policy, so `bcdedit /set testsigning on` returns *"The value is protected by
Secure Boot policy"* no matter who runs it. That is a firmware switch. Until it is off, a
self-signed kernel image cannot be loaded by design.

---

## December 7, 2026 — seventh pass (the driver actually compiles)

### Why it never built before

`build.ps1` picked the **newest** SDK version directory. `10.0.26100.0` is installed but ships
user-mode headers only; the kernel headers live under `10.0.22621.0`. So the script reported
`WDK_NOT_FOUND` on a machine that had the WDK all along.

Fixed: it now walks versions newest-first and takes the first one that actually contains
`km\ntddk.h`, then resolves the matching `Lib\<ver>\km\x64`. Two more real errors followed
that one:

- The 22621 kernel headers do not declare `MmCopyVirtualMemory` even though ntoskrnl exports
  it. The prototype is now declared in the source.
- A raw cl/link driver has no WDK entry stub, so the link failed on `NtProcessStartup`. Fixed
  with `/ENTRY:DriverEntry`.

`616ware.sys` now builds: **4,096 bytes**, PE32+ x64, subsystem 1 (native), imports
`ntoskrnl.exe` for `MmCopyVirtualMemory` and `PsLookupProcessByProcessId`.

### Signing

New `kernel/sign.ps1`: creates a `CN=616WARE Test Signing` code-signing certificate, signs the
image SHA-256, exports `616ware-test.cer`, and installs it into `LocalMachine\Root` and
`LocalMachine\TrustedPublisher`. Reports whether test signing is on and prints the exact
`bcdedit` command when it is not. `-Remove` undoes it.

### Loading

- `616ware.sys` is shipped next to the exe.
- New **Restart as administrator** button in the Kernel tab — relaunches the panel through UAC
  so `sc create` / `sc start` can succeed.
- The install path still maps every failure to a sentence instead of a number.

### Verification

`--kernel-test`: `image: present`, `error 2, driver service not installed` — correct for a
non-elevated shell, which is what this box is. `sc create` returns error 5 (access denied)
without elevation, and the panel says so. `--web-test` 347 settings / 340 `opt.*` / 13 panels,
no overflow. `--self-test`, `--menu-test` pass.

---

## December 7, 2026 — sixth pass (kernel + shape)

### Kernel option on load

A real driver, not a switch that pretends.

- `kernel/616ware.c` — WDM driver, ~7.6 KB. Creates `\Device\616ware` with the
  `\DosDevices` link, four IOCTLs (`SET_PID`, `READ`, `WRITE`, `BASE`), all
  `METHOD_BUFFERED`. It holds a referenced `EPROCESS` and copies with
  `MmCopyVirtualMemory`, so **no handle is ever opened in the game** — nothing that strips
  handles or watches `NtOpenProcess` can see the read.
- `kernel/build.ps1` — compiles it with whatever WDK + MSVC are installed and names the
  missing piece when they are not (`WDK_NOT_FOUND`, `MSVC_NOT_FOUND`).
- `Kernel.cs` — user-mode loader. Installs the service with `sc create` / `sc start`,
  opens `\\.\616ware`, binds the pid, and maps every Win32 failure to a sentence
  (`error 5, access denied, run as administrator`, `error 577, image signature rejected`,
  `error 1275, driver blocked by the loader`).
- **The transport is swapped, not duplicated.** `Memory.ReadRaw`, `Memory.Read` and
  `Memory.SetBytes` check `Kdrv.Live && Kdrv.Pid == pid` and route through the driver. With
  the bridge attached every existing module reads and writes through the kernel; with it off
  the next read falls back to `ReadProcessMemory`.
- **Kernel tab** — status card, install, attach, detach, uninstall, image path, and the reason
  for any failure.
- **Settings → Panel** — `Load driver on start` and `Kernel memory path`, both saved in the
  config, so a session left on kernel mode comes back on kernel mode.
- `--kernel-test` writes `kernel-test.txt`: image presence, device open, status, bound pid,
  read probe.

Unsigned images need test signing or DSE off; `kernel/README.md` has the exact steps and the
panel reports error 577 rather than a shrug.

### Shape

- Width **880** (was 940), min 720. Height is still `WorkArea.Height * 0.95` — long down the
  screen.
- Shell radius **22 px**, cards **20 px**, rail items and every control are full pills. The
  window region factor moved to `0.024` so the OS clip matches.
- Rail labels no longer truncate: the count chip that was eating the width is gone (the card
  headers still carry the counts).

### More

- **Search** field in the header, `ctrl f` to focus, `Escape` to clear, matches descriptions
  as well as labels.
- **Pin** any row with a right-click — a **Pinned** card sits at the top of every tab, gold
  spine, survives restart.
- `ctrl 1` … `ctrl 9` jump to a tab.
- **347 settings**, 340 of them engine-backed, each with a plain-English second line.

### Cache bug that made the last two passes look like nothing changed

WebView2 was serving `ui.html` out of its disk cache even with the `?v=ticks` query, so a
rebuilt panel could render the previous page. `BustUiCache()` now compares `ui.html`'s write
time against a stamp file and wipes the profile only when the page actually moved.

### Verification

`--web-test`: 347 settings, 340 `opt.*`, 13 panels including `Kernel 2`, no horizontal
overflow, bridge PASS. `--self-test` and `--menu-test` pass. `--kernel-test` correctly
reports `image: MISSING` and `error 2, driver service not installed` on a box with no WDK,
which is the honest answer. `--lighting-test` and `--camera-test` reported `engine not
attached` this run because no game session was open.

---

## December 7, 2026 — fifth pass (height, words, load)

### The window

Tall, not wide. `Width=940`, and the height is `SystemParameters.WorkArea.Height * 0.94`,
so it runs most of the way down whatever screen it opens on instead of being pinned to a
fixed number. Minimum 760 × 760. The rounded window region factor moved to `0.018` so the
OS clip matches the 16 px CSS radius.

### Every corner rounded

Card 16 px, row hover inherits the card curve, every control is a pill: selects, key
buttons, text fields, buttons, the search box, the toast, the count chips, the window
buttons (circles), the colour swatches (circles), the slider thumb, the scrollbar. There is
no square edge left in the panel.

### Every option explained

344 settings, 344 plain-English descriptions. Each row is now two lines — what it is, then
what it does:

```
Aim assist                          [ o ]
Locks your aim onto the closest target in range.
```

- Toggles, sliders, selects, colours and keybinds all carry a hint.
- Slider hints sit under the label, above the track, so the description never fights the
  value chip for the same line.
- Hints wrap to two lines instead of truncating with an ellipsis.
- Search matches the description as well as the label, so "wall" finds Noclip, Chams and
  Skeletons without knowing what they are called.

### Search that actually works

The `query` variable existed but nothing ever wrote to it — the search was dead code. There
is now a real field in the header, `ctrl f` focuses it, `Escape` clears it, and typing
re-renders every tab into one filtered grid with the matched text highlighted in both the
label and the hint.

### Pinning

Right-click any row to pin it. Pinned settings appear in a **Pinned** card at the top of
every tab, marked with a gold spine and a star. Stored in `localStorage` under
`616ware-pins-v1`. Right-click again to unpin.

### Hotkeys

`ctrl 1` … `ctrl 9` jump straight to a tab.

### Load

This is the part that was making the machine miserable.

- **The overlay was painting twice per frame.** `paintTimer` fired every 8 ms *and*
  `CompositionTarget.Rendering` called the same `Render()`. `Render()` now compares the
  frame stamp and returns before touching the visual tree if the frame has not moved, with a
  120 ms heartbeat so a frozen game still reacts to a config change. Fallback tick is 16 ms.
- **The pose thread walked the whole roster at 125 Hz**, independent of the sampler that had
  just walked it. It now skips any iteration where `frame.Stamp` has not changed — one walk
  per published frame instead of two to three.
- **`timeBeginPeriod(1)` was set process-wide** for the life of the app. The sampler already
  uses a `CREATE_WAITABLE_TIMER_HIGH_RESOLUTION` timer, so the global 1 ms system timer
  resolution was buying nothing and making every other process on the box busier. Removed.
- **`backdrop-filter: blur(18px)` on every card** is gone. It is the single most expensive
  property in the panel and on a dark background a translucent fill reads the same.
- **The preview bitmap** (320 × 430 `RenderTargetBitmap` + PNG encode + base64) was rebuilt
  on every config change. Now throttled to one per 250 ms.
- **Snow** runs at 30 fps instead of 60 and scales its flake count to a third of the old
  density.

### Verification

`--web-test` 345 settings / 338 `opt.*`, no horizontal overflow, 12 tabs, 48 rendered hints
on Aimbot alone. Screenshotted at 940 × 1250: two columns, hints wrapping, search returning
16 cards for "speed". `--self-test`, `--menu-test`, `--lighting-test` and `--camera-test`
pass. Console clean, both fonts loaded.

---

## December 7, 2026 — fourth pass (type + rail)

### The type

Two real faces, shipped beside the binary in `fonts/` and loaded through `@font-face`
off the same `https://616ware.local/` origin the panel already runs on, so it works with
no network:

- **Inter** — every label, row, control and note. `fonts/inter-latin.woff2`, 48,256 bytes,
  variable 400–700, latin subset.
- **Space Grotesk** — brand, card titles, tab counts, keybind chips and slider readouts.
  `fonts/space-grotesk-latin.woff2`, 22,288 bytes, variable 500–700, latin subset.

Nothing falls back to Segoe UI on a normal Windows box. Base size went 12 → 13 px, rows
26 → 34 px, controls 19 → 24/27 px, and tabular numerals are on globally so values stop
jittering as they change.

### The rail

The horizontal pill strip is gone. Navigation is a 172 px left rail: 38 px rows, 15 px
icons, a filled accent panel on the active row, a 2 px glowing bar on its left edge, and a
count chip pushed right. Labels have room to breathe instead of being squeezed into a
scrolling strip.

The window grew to **900 × 980** (min 780 × 700) to pay for the rail. Body is a two-column
grid at 14 px gutters, cards at 13 px radius.

### What was actually wrong before

- The slider track was a 4 px `<input>` with a 14 px thumb, so every knob hung below its
  track. The input is now 12 px tall and the 4 px band is painted through `background-size`,
  which centres it under the thumb.
- `T("local.snow")` and `T("local.lights")` were declared without a default, and `T` does
  `v:!!v` — so both decorations defaulted **off** and the fairy lights never rendered at
  all. They now default on, and the prefs key moved to `v5` so the stored `false` is dead.
- Every `B()` button was wrapped in its own `.btns` strip, which stacked six preset
  buttons one to a line. Consecutive buttons now flush into a single wrapping strip.
- `Configs` and `Lua` rendered edge to edge while everything else sat in columns. Both are
  capped at 640 px.

### Colour

`#070d0c` base with an emerald radial at the top left and an icy one at the bottom right.
Cards are `rgba(255,255,255,.042)` glass on a `.075` border — neutral glass instead of the
green-tinted wash that made everything read as one flat slab. Accent `#7dd3fc`, on-state
emerald `#34d399`, toggles 38 × 21 with a 15 px knob.

The pines moved out of the content area and into the 32 px footer strip as a 380 px
treeline, so they never sit under a card.

### Verification

Rendered at the shipped 900 × 980 through a local static server and screenshotted on
Aimbot, Players, Settings and Configs. `document.fonts` reports
`Inter:loaded`, `Space Grotesk:loaded`; console clean; no horizontal overflow.
`--web-test` 345 settings / 338 `opt.*`; `--self-test`, `--menu-test`,
`--lighting-test`, `--camera-test` pass.

---

## December 7, 2026 — third pass (winter skin)

### The skin

The layout did not move. The paint did.

- Background is a deep evergreen-to-night gradient (`#0b1915` to `#12161f`) with two soft
  radial glows, one icy at the top left and one cold blue at the bottom right.
- Cards are frosted glass: `rgba(16,34,29,.55)` to `rgba(11,25,21,.62)` with a 14 px
  `backdrop-filter` blur, a 1 px icy border at 13% alpha, and an inset top highlight.
- Accent is icy cyan `#7dd3fc`. Active toggles are emerald `#22c55e`; the header tag and the
  card title ticks are festive crimson `#ef4444`; the fairy-light run adds warm white and
  gold `#f5c76a`.
- Slider thumb is a white 10 px knob with three stacked shadows, so it reads as glowing snow.
  Track fill is the accent colour, computed from the value on every input event.

### The decorations

- **Fairy lights** — one SVG curve across the top of the shell, ten bulbs on a 3.4 s
  `twinkle` keyframe with staggered delays, each bulb under a double `drop-shadow` in its own
  colour. Header content is padded 14 px from the top so the bulbs never overlap text.
- **Snow** — a `<canvas>` behind the chrome, full window, DPR-capped at 2. Flake count is
  `clamp(26, w*h/11000, 80)` so a small panel is not buried and a large one is not bare.
  Each flake has its own radius, fall speed, drift, wobble phase and alpha. Frame delta is
  clamped to 64 ms so a stalled frame cannot teleport the field. The loop short-circuits when
  the panel is hidden or the snowfall switch is off.
- **Pines** — one SVG at the bottom of the shell: six fir silhouettes at descending heights
  with frosted caps, plus a solid treeline band. Pointer-events off, so the footer stays live.

### Switches

Two local switches in **Settings / Panel** own the decorations, stored in `localStorage`:

- `local.snow` — snowfall.
- `local.lights` — fairy lights.

Both survive a restart, because they are panel preferences, not engine settings. The other
three local switches (`local.compact`, `local.flat`, `local.nofx`) still work.

### Theme

`opt.UiTheme` now has three values that actually repaint the accent:

- **Winter** — `#7dd3fc` (icy cyan, default).
- **Frost** — `#bae6fd` (pale ice).
- **Emerald** — `#22c55e`.

`ui.accent` overrides all three when a custom colour is picked.

### Verification

`--web-test` reports 343 settings, 338 `opt.*`, no horizontal overflow, panels
`[Aimbot 49, Silent 14, Rage 31, Players 112, World 39, Movement 45, Lighting 25, Camera 6,
NPC 10, Configs, Lua, Settings 13]`. `--self-test`, `--menu-test`, `--lighting-test` and
`--camera-test` all pass.

---

## December 7, 2026 — second pass

### The panel

Rebuilt around the Matcha-style silhouette: a tall, portrait, thin-bordered rectangle with
rounded corners, a header strip (brand left, connection and build right), a pill tab row,
a two-column body and a footer strip carrying the sampler rate, paint rate and active config.

- Twelve modules: Aimbot 49, Silent 14, Rage 31, Players 112, World 39, Movement 45,
  Lighting 25, Camera 6, NPC 10, Configs, Lua, Settings 13 — **343 bound settings**.
- Rows are 26 px: label left, control right, value right-aligned in the accent colour on a
  slider row. Sections are cards with a small uppercase title and a count; hover a card
  header for collapse and reset.
- Two real grid columns instead of CSS multicol. A fragmentation column can be stretched by
  its content; a grid track cannot, so a long label can never widen the panel again.
- The window region is now a rounded rectangle (`CreateRoundRectRgn`) instead of a chamfered
  polygon, and it is still hit-tested by the OS, so clicks reach the page.

### Void spam

It was chat spam. It is now what the name says: the rig is dropped into the void and pulled
back on a cycle.

- `VoidSpam` teleports to `anchor.Y - VoidDepth` and back every `VoidHold` ms.
- Health is re-asserted to the value captured on enable on **every** cycle, and once more when
  the switch goes off, so the drop cannot kill.
- The anchor is the spot the rig was standing on, and switching off returns to it.
- Chat spam kept its own switch (`ChatSpam`) with the same message, interval and open-key rows.

### Lighting

The whole tab was gated behind `LightingOverride`. Every switch now owns its field:

```
any = LightingOverride || Fullbright || AmbientOn || OutdoorOn || ShiftOn
      || BrightnessOn || ExposureOn || ClockOn || ShadowOn || FogOn
      || DiffuseOn || SpecularOn
```

Turn on "Ambient colour" alone and it writes; turn it off and the captured original comes back.

Proven end to end by `--lighting-test`:

```
PASS: before=0.51,0.51,0.51 applied=1.00,0.00,0.00 restored=0.51,0.51,0.51 (single field switch, master off)
```

### Camera

Same gate problem, same fix. `CameraFov` and `CameraZoom` apply when they are moved away
from stock, with or without the override switch; the override just pins them while the game
rewrites the camera. The FOV hold now resolves the camera itself instead of waiting for the
sampler to hand it a pointer, so it keeps working with the panel open and the game unfocused.

`--camera-test`: `PASS — Before=70 Applied=80 Restored=70, status Active`.

### Movement

- Velocity speed now writes `WalkSpeed` as well as the assembly. Games that read the property
  for their own controller move; games that rewrite it are still driven through the assembly.
- Velocity jump writes `JumpPower` + `UseJumpPower` on the same edge as the assembly write.
- Every other switch in the tab was already wired and still runs from the assist thread, before
  the focus gate, so toggling in the panel takes effect without clicking back into the game.

### Verification

- Clean build, zero warnings.
- `--self-test` PASS — includes new void bounds and the config round trip.
- `--web-test` PASS — 343 settings, 12 modules, tab row fits without scrolling, two columns
  without horizontal overflow, accessible switches, native bridge round trip.
- `--lighting-test` PASS, `--camera-test` PASS.

---

# 616WARE — input fix + redesign

## December 7, 2026 — the click fix

The panel could not be clicked because the window was layered. `AllowsTransparency=true` makes a WPF window a `WS_EX_LAYERED` window, and a layered window never forwards hit testing to the WebView2 child HWND — every mouse event died between the two. Nothing in the old panel could be toggled, which is why the exploits looked dead.

The window is opaque now and the hexagon is cut with a real window region (`CreatePolygonRgn` + `SetWindowRgn`). The OS hit-tests that shape, so clicks reach the page, and the four chamfers still pass clicks to the game underneath.

Resizing works again too: `WM_NCHITTEST` answers the six-pixel edge zones with the proper HT codes, so a borderless window can still be dragged at its corners.

## The panel

Full rewrite of `ui.html`.

- Twelve modules across a horizontal tab strip: Aimbot (49), Silent (14), Rage (28), Players (112), World (39), Movement (45), Lighting (25), Camera (6), NPC (10), Configs, Lua, Settings (15).
- **342 bound settings**, 336 of them direct `opt.<Field>` rows — every row maps to a real field, so nothing in the panel is decorative.
- Cards with collapse, section reset and section copy. Search matches label, help text and value across every module at once.
- Key capture for every bind, including mouse buttons. `*` any `int` field ending in `Key` is treated as a bind on one code path, so `TeleportKey` no longer round-trips as the number 86.
- Accent, Frost and Violet themes, interface scale, compact rows, flatten and disable-transitions toggles. Panel preferences live in localStorage; game settings live in config files.
- `/` focuses search, `Escape` clears it, Insert toggles the panel, F8 pauses.

## Configs, not profiles

Every config is a file: `%LOCALAPPDATA%\616WARE\configs\<name>.xml`, with `active.txt` naming the last one used. Load, save, save-as, duplicate, rename, delete, export, import, open folder. No slot cap. Loading neutralises aim, movement, freecam and every other write first.

## What actually moves the character

The client rewrites `WalkSpeed`, `JumpPower` and camera FOV from its own state each frame, so property writes read as "nothing happened". Defaults now use the surfaces the physics step consumes:

- Speed → **Velocity**: writes the horizontal assembly in the camera-relative key direction.
- Jump → **Velocity**: writes vertical assembly speed on the jump edge only.
- Blink to cursor on V, `TeleportDistance` studs along the cursor ray.
- Freeze self, Anti fling, Anti void (returns to the last safe position below Y −40), Fullbright with exact restore.
- Hitbox expander → every part, using the primitives the roster already collected.

Silent aim keeps its own window and priority, four redirect surfaces (Auto / Mouse / Camera / Viewport), `Nearest` body point, `SilentPing` server lead and a ForceField filter. Aimbot gained per-axis gain, an acquisition delay, a real sticky radius in pixels and a prediction gate.

## Verification

- Clean build, zero warnings.
- `--self-test`: PASS — projection, input ABI, settings bounds, silent bounds, Lua bridge, config round trip, visibility policy.
- `--web-test`: PASS — native bridge round trip, 342 settings, 12 modules, preview bitmap, no horizontal overflow, accessible switches.
- `--menu-test`: PASS — toggle hides, repeat debounced, reopens topmost, overlay stays hidden behind it.
- Input: a synthetic click over the panel reached the page and hit the element under the cursor, with the window reporting `WS_EX` without `LAYERED`.

Silent aim is a client redirect. It cannot create a server-authoritative hit, and a server that validates from accumulated raw input will ignore it.

---

# 616WARE — hex build

## Hex update (December 7, 2026)

Built by Olivia — https://discord.gg/ojailbreaks

Run `616WARE.exe` (this build). Rebuild with `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`.

### Panel

The whole interface is new. A dark hexagonal shell with an angled silhouette, a module rail of hex-badged tabs, a live ESP stage and a full-width settings surface. No external fonts, no canvas snow, no per-frame background work — the panel is static DOM plus one status update every 100 ms.

- 11 modules, 348 bound settings, 298 of them exposed directly as `opt.*` rows.
- Every row is generated from the same model, so search, section reset, section copy, per-axis gain, hex colour chips and clipboard copy/paste work everywhere.
- Search runs across the module name, section name, label, help text and current value.
- Interface preferences (compact rows, glow, motion, preview column) are stored on this machine in localStorage; game settings are stored in the config files.
- Keyboard capture accepts keys and mouse buttons; Insert and F8 stay reserved.

### Configs, not profiles

Three slots are gone. Every config is a file in `%LOCALAPPDATA%\616WARE\configs\<name>.xml`, with `active.txt` pointing at the last one used. The Configs tab lists all of them and gives load / duplicate / rename / delete / save / save-as / export / import / open-folder. Loading a config never arms aim, movement, freecam or any other write; the load path neutralises every action first.

### Silent aim v2

- Independent `Silent FOV` and `Silent priority`; the silent window no longer borrows the aimbot radius.
- `SilentAuto` ignores cursor proximity and selects by priority anywhere on screen.
- Four redirect modes: **Auto** (mouse pair first, camera fallback), **Mouse** (MouseService `InputObject` pair), **Camera** (pose written for the firing frame), **Viewport** (packed `Camera.Viewport`).
- `Nearest` aim point picks head when the head ray is clear, torso when it is not.
- `SilentPing` adds configurable server lead on top of `SilentLead`, clamped by `SilentLeadLimit`.
- ForceField targets can be excluded with `SilentSkipProtected`.
- Held fire keeps the redirect alive; the hook writes before the click, the assist loop maintains it while the button is down.

### Aimbot v2

- Per-axis gain (`AimHorizontal` / `AimVertical`); 0 leaves that axis to the player.
- `AimPrediction` gates velocity lead; `AimAcquireMs` stops a flick from chasing every body on the way; `AimStickyRadius` is a real pixel window instead of a fixed multiplier.
- `AimSkipProtected` drops ForceField targets.
- Learned counts-per-pixel sensitivity, exponential smoothing, snap lockout and the carried camera pose are unchanged — they were the parts that already worked.

### Exploits that actually move the character

The client rewrites `WalkSpeed`, `JumpPower` and camera FOV from its own state every frame, which is why property writes looked dead. This build defaults to the surfaces the physics step does read:

- **Speed → Velocity** writes the horizontal assembly in the camera-relative key direction. **Property** remains for games that never clamp `WalkSpeed`.
- **Jump → Velocity** writes the vertical assembly on the jump edge. **Property** writes `JumpPower` + `UseJumpPower`.
- **Blink to cursor** (key V by default) teleports along the cursor ray, `TeleportDistance` studs, paced at 5 Hz.
- **Freeze self**, **Anti fling**, **Anti void** (returns to the last safe position below Y −40), **Fullbright** with exact restore.
- **Hitbox expander → every part** uses the primitives the roster already collected; head-only stays the default.
- Every group keeps its own try/catch, so one dead offset cannot abort the rest.

### Performance

The overlay painter is untouched and still measures ~2.4 ms of recording per frame at 60 players + 20 NPCs + 1,400 parts. The panel no longer runs a canvas animation or pushes a preview render unless a setting changed. Repaint cap, sampler ceiling and the assist-loop yield rules from the previous build are unchanged.

### Verification

- Clean build with the bundled .NET Framework compiler: zero warnings.
- `--self-test`: PASS — projection, input ABI, settings bounds, silent bounds, Lua bridge, serialization, visibility policy.
- `--web-test`: PASS — native bridge (`BoxPadding` 13, `HeadMarkerStyle` Dot round-trip), 348 settings, 11 panels, preview bitmap, no horizontal overflow, hex frame, accessible switches, config list.
- `--paint-bench`: 2.43 ms/frame recording with the full panel; 54.68 ms software raster including a 33.11 ms empty-frame floor.
- `--diagnose`: attaches to `version-a6be0dc9d0dd480e`; DataModel, Workspace, Lighting and MouseService chains resolve; local character was not spawned in the test round, so live aim/exploit behaviour still needs a session with a character.

Silent aim is still a client redirect. It cannot create a server-authoritative hit, and a game that raycasts from accumulated raw input or validates on the server will ignore it. That limit is the machine's, not the panel's.

---
# 616WARE

## Christmas update

Built by Olivia — https://discord.gg/ojailbreaks

Run `616WARE.christmas.exe` for this build. Rebuild with `powershell -ExecutionPolicy Bypass -File .\build.ps1 -OutputName 616WARE.christmas.exe`.

The pine-green Christmas panel adds persistent favorites, an enabled-switch filter, optional inline explanations, compact spacing, keyboard focus indicators, accessible switches, and search across setting names, groups and help. At narrower widths the preview hides to leave room for the controls. Interface preferences stay on this computer.

Rage has independent player/NPC selection, protected-target exclusion, sticky targeting, range, priority and body-part controls. The click multiplier now schedules individual clicks rather than sleeping inside a burst. Requested rate is base CPS times multiplier, limited by Maximum clicks per second (2–120; default 60). Scheduler delays reduce achieved rate; missed deadlines do not accumulate clicks. The ordinary aim multiplier generates additional clicks at base CPS times (multiplier minus one) while both buttons are held. These settings do not multiply damage or bypass weapon/server cooldowns.

Character discovery checks HumanoidRootPart, Torso, LowerTorso and UpperTorso and verifies the part class. Missing heads fall back to the resolved root. This broadens support for Humanoid rigs; custom controllers and game-specific weapons are not universally supported. Desync is explicitly marked unavailable because this external has no verified replication-control path.

Visibility checks now reject missing map data, invalid coordinates and rays outside the 450-stud scan range. Leave visibility checks off if targeting outside the scanned area is intended. The map scan still cannot establish server hit acceptance.

Offline verification: `--self-test` checks geometry, settings bounds, click pacing, body-part selection, Lua and serialization. `--web-test` writes `winter-ui-test.txt`, `web-test.txt`, and `web-ui.png`; it checks the real WebView2 settings bridge, favorites, active filters, help search, switch accessibility and panel overflow. Live gameplay compatibility and server shot acceptance require separate testing.

Native Windows x64 control center and external overlay for Roblox. Run `616WARE.exe` beside the game; no SDK installation is required. Source, MoonSharp, WebView2 runtime DLLs and a local compiler build script are included.

## Controls

- **Insert** shows or hides the panel. **F8** pauses/resumes every overlay, aim, movement, camera and Lua action.
- Aim starts **off** on every launch. Enable Aimbot, then hold the binding while Roblox has focus. Default: right mouse button. Bind capture supports keyboard keys, mouse buttons and both side buttons; Escape cancels. Insert and F8 are reserved.
- Aim rotates the camera in memory at the assist rate, re-asserting the carried pose so the client's per-frame camera rewrite cannot own the rendered frame. The aimed pose is carried between writes and only moves toward the target; deriving it from the client's freshly rewritten pose every frame re-applied the same fraction of the same error forever and read as strobing between the real and corrected angle. Smooth mode advances the carried pose by a 4 ms + `Smoothing` × 0.7 ms time constant (about 36 ms at the default 45); Snap and rage step the whole way each frame. The aim point is re-read from the character at the moment of the write, so a strafing target is not followed through a stale sample. The camera path is the only correction while it is available; the injected-mouse controller runs only if the camera write fails, so two controllers never fight over the same error. This works with the binding held even when the right mouse button is not, because it does not depend on the client accepting injected raw input. Sticky targeting keeps a target inside a larger FOV window.
- Silent aim has three redirect paths. **Viewport** (default) scales the packed `Camera.Viewport` field at `Camera+0x284`, the size the client projects `ViewportPointToRay` and `Mouse.Hit` through, so the shot ray lands on the target while the image, camera and OS cursor stay put. The engine recomputes that field from the render size every frame, so the silent path hammers it at up to ~800 Hz while a target is held and rewrites it once more inside the click hook before the click is delivered; `--viewport-test` proves the field is live and that sustained writes win the race (14/20 samples held on the current client). If the target drops off the cursor during the firing window, the last aimed pair stays on the field while the button is still down instead of restoring the real viewport mid-shot. **Mouse** writes the cursor pair in the MouseService `InputObject`; `--mouse-pairs-test` now confirms it tracks the live cursor on this client (`+0xBC` held `960,509` against a cursor of `960,508`, distance 1 px), so it is a real redirect path rather than a dump artefact, but it is only meaningful where the game builds its fire ray from that pair. **Camera** writes the camera rotation so the target projects onto the click pixel on the click frame, re-applies the same 36 bytes every assist tick while the button is physically down and for `Redirect hold` ms after release (16-50 ms), and restores only then - games often run the fire event a frame or two after the click message, and restoring at the nominal hold was why silent aim looked armed and still missed. Each mode owns exactly one redirect. Stacking two on one shot is worse than either alone: the camera rotation moves the target's pixel, so a cursor pair or viewport written for the pre-rotation pixel points somewhere else and the shot misses in a third direction. A mode that cannot write its own path falls through to the camera redirect instead of delivering a click with no aim. Neither path sleeps in the hook. The pair offs... (line truncated to 2000 chars)
- Visuals: corner/full/rounded/chamfer boxes, box shadow, corner ticks, dynamic corner length, outer glow, rainbow border, pulse, gradient outline, dashed boxes, OBB (3D oriented box), per-limb capsules, dense per-part wireframe, convex-hull chams, dead chams, gradient fill, scanline fill, box opacity, padding and corner radius. Visibility: wall-occlusion raycast against the scanned workspace OBBs, cached for 45 ms per entity so a wall crossing the ray cannot strobe the colour, visible/occluded colors, friend-name list with highlight, distance fade. Labels: system font picker, shadow/outline/none, alignment, uppercase, pills, truncation, bold, distance scaling, per-label background, weapon/team/speed/elevation/posture/back-turned/aim-alert/BOT/IMMUNE/debug tags. Bars: left/right/bottom, horizontal, segments, damage decay ghost, gradient or accent, rounded ends, backdrop, inline value, percent mode, auto-hide, low-HP pulse, damage popups. Skeleton: gradient limbs, joint nodes, head sphere, spine curve, distance LOD, thickness scaling, visible-only shading, dashed occlusion, glow, hand/weapon anchors. World: ground ring, direction arrow, look tracer, player trails, sound ripples, tapered snaplines, off-screen arrows with distance scaling, radar with cone/square/elevation and NPC plotting. Crosshair has outline, dot and gap controls.
- Sound ESP draws an expanding ring at the position where a moving player last made noise; sonar plots every roster entry around the local character with the camera yaw as its forward axis.
- ESP runs the sampler and the renderer as separate loops: the matrix and each character's head/root are re-read at paint time, velocity is time-constant filtered (60 ms) so prediction does not shiver on two-sample noise, and a half display frame of lead covers DWM composition. Boxes stay glued while the target strafes and while the camera moves. Geometry cache rate is configurable (10–500 ms, 33 ms default) and only affects limb/animation shape; translation is always live. The rebuild interval is distance-scaled (120 ms inside 170 studs, 200 ms to 400, 300 ms beyond) and phase-spread per actor: world-space part corners are a shape sample, not a position, so rebuilding every character 25 times a second was sampler cost with no visible effect. Sampled head/root follow the same rule: every sample inside 120 studs, 28 ms to 260, 45 ms to 500, 70 ms beyond, because paint re-anchors from a live read and the aim write re-reads its target. The weapon scan and head-direction read run only for the settings that display them, not for every actor every half second.
- The layered overlay is software-composited and one `PushOpacity` around per-entity geometry allocates a surface the size of the window. The health-bar backdrop and chams used one per actor, which is why a populated server turned into a 2 fps raster. Backdrop, chams, distance fade and box pulse now bake their alpha into the brush/pen instead, and full-opacity layers are skipped. `--paint-bench` renders the same 60 player + 20 NPC scene through a `RenderTargetBitmap` as well as recording it: on this machine the full scene went from ~550 ms/frame of software raster to ~37–45 ms when the per-entity layers were removed. The absolute raster number is pessimistic (the RTB path is not the layered-window path), but it tracks the frame cost the overlay pays.
- NPC tab scans `Workspace` four levels deep for Models with a Humanoid and renders boxes, wireframe, chams, names, health and distance independently of player ESP. The scan walks up to 6,000 nodes every two seconds; the old 1,200-node budget was consumed by loose map parts before it reached the folders NPCs live in, which is why populated maps shipped an empty NPC roster. NPC ESP is on by default at 80 NPCs and 800 studs. NPCs are valid aim, silent-aim and rage targets.
- Rage tab: Rage aimbot selects by its configured priority within Rage FOV and maximum range, aims at the selected body part, and can fly above the target (`Rage fly`, `Height above head`). Auto fire clicks at the configured rate while a target is locked. Anti-recoil anchors the firing pitch while leaving yaw under the mouse. Spinbot rotates the local character root only — the camera never moves. Void spam opens chat with Enter and repeats a message on an interval.
- Movement: speed, fly and noclip are external writes. Fly direction is read from the camera each tick, so a large silent-aim pulse will bend the flight vector. Noclip also has a **Shoot through walls** toggle: while it and noclip are both on, `PrimitiveFlags::CanQuery` (0x20) and `CanCollide` (0x8) are cleared on the scanned map parts nearest the player (1,400 parts within 450 studs, sorted by distance, nearest kept when capped). CanQuery is what a default raycast reads; CanCollide is what a raycast with `RespectCanCollide` reads, so both paths let the shot through. Every part's original flag byte is saved before the first clear and written back when either toggle goes off. This is a client-side raycast change: a game whose server re-raycasts the shot will still stop the bullet at the wall. `--wallbang-test` clears the same bits with the same geometry, waits 300 ms and restores: on the current client `parts=642 canQuery=530 canCollide=520 cleared=530 held=530/530 restored=642/642`, i.e. the client does not rewrite those flags.
- Lighting tab overrides Ambient, OutdoorAmbient, ColorShift top/bottom, Brightness, ExposureCompensation, ClockTime, ShadowSoftness, Fog start/end/color, EnvironmentDiffuseScale and EnvironmentSpecularScale. Every written field is saved first and restored when the override is disabled, the game loses focus, or the tool exits.
- Camera tab overrides FOV with zoom (50–250 %) and camera type (Custom/Fixed/Scriptable). Field of view restores on toggle-off and on exit.
- Exploits → Movement: speed, fly, noclip, shoot through walls (while noclip is on), jump power, hip height, bunnyhop, infinite jump, no jump cooldown, jetpack, spider climb. Speed and the humanoid toggles are re-asserted from the assist loop at up to ~1 kHz, the same rate fly writes the assembly, because the client rewrites WalkSpeed, JumpPower and FOV from its own state every frame; a property written only by the 144 Hz sampler loses the race for the physics step. `--exploit-stick-test` measures it: on the current client WalkSpeed is rewritten to 16 and FOV to 1.92 rad within 180 ms, while JumpPower, UseJumpPower, HipHeight, PlatformStand and gravity stay written. Speed also watches the property it wrote: if any value comes back while the toggle is on (not just the authored one), it switches to writing the horizontal assembly velocity in the camera-relative key direction after eight sightings, so a game that clamps WalkSpeed to its own number still moves at the configured speed. Vertical velocity is left to the controller.
- Exploits → Misc: freecam (WASD + Space/Ctrl, camera only), freecam teleport, gravity, rage teleport, platform stand, anti-aim, underground, slow fall, instant fall, quick stop, long neck, orbit target. Rage teleport and orbit act on the current rage target.
- Exploits → Hitbox: hitbox expander with scale (50–500 %) and visualize hitboxes. Expanded sizes are saved per primitive, always scaled from the captured original (never from the already-expanded live size), widened on the horizontal axes only and capped at 10 studs, and restored when disabled. Height stays as authored so the head collider cannot grow down into the torso and make the solver resolve a self-overlap.
- Exploits → Unsafe: freeze players (walk speed 0 with saved restore), no knockback, anti-AFK.
- Exploit liveness: every feature group in `Exploits` runs behind its own `try/catch`, so one dead offset cannot abort the features registered after it for that tick. The status line carries `landed=<hex bitmask>` (bit 0 lighting, 1 camera type, 2 anti-AFK, 3 freeze, 4 hitbox, 5 gravity, 6 humanoid, 7 jump/spider, 8 fall/knockback, 9 underground, 10 freecam teleport, 11 rage teleport, 12 rage fly, 13 anti-aim, 14 long neck, 15 orbit/freecam) and `fault=<block>:<exception>` for the most recent throw, which is cleared on the next clean tick.
- Settings: menu key, panic/unload key, CPU priority of the game process, raycast origin, watermark, keybind list, anti-capture (`SetWindowDisplayAffinity`), overlay repaint cap (30–360 Hz, default 90), uncap overlay (ignore the cap), cache rate, interface scale (75–150 %), menu animation, unload. The layered window is software-composited, so every invalidation costs a full transparent-window raster; repainting at the sampler rate burned DWM time for no visible gain. The cap keeps the overlay at display smoothness and leaves the painter and input handling room. Sampler rate defaults to 144 Hz and is capped at 240 Hz — enough for a 240 Hz display, because aim and ESP re-read positions at paint time and no longer need a 300+ Hz sample loop. The assist thread yields between updates instead of free-running, which keeps the client and overlay from competing for a core. The panel has live search with match highlighting, right-click reset on every row, Ctrl+Z/Ctrl+Y undo-redo, colour swatches with stored recent values, hex copy/paste, accent sync across every visual colour, five presets and Base64 config export/import through the clipboard. The preview stage rotates by drag and zooms by wheel, and can simulate standing, crouching, airborne, low-HP and occluded states. Profiles still save locally in `%LOCALAPPDATA%\616WARE`; loading one leaves aim, silent aim, rage, spinbot, void spam, camera override, movement and all new exploit toggles off.
- Lua tab runs a sandboxed Lua script through MoonSharp. The `game` object exposes `Players()`, `Npcs()`, `PlayerName(i)`, `PlayerHealth(i)`, `PlayerDistance(i)`, `PlayerX/Y/Z(i)`, `NpcName/Health/Distance/X/Y/Z(i)`, `LocalX/Y/Z()`, `Teleport(x,y,z)`, `SetWalkSpeed(v)`, `CameraLook(yaw,pitch)`, `Chat(text)` (queued until the Roblox window regains focus) and `Notify(text)`; `log(text)` and `print(text)` write to the output pane. Helper functions `players()`, `npcs()`, `localPosition()`, `teleport()`, `walkspeed()`, `camera()` and `chat()` are preloaded. Scripts get Basic/String/Math/Table only; `os`, `io`, `debug` and dynamic loading are unavailable.

## Transport and input path

- **Reads:** user-mode `ReadProcessMemory` through a single writable handle, with a per-thread pooled scratch buffer and fixed-size frame slots. No kernel driver, no DMA card, no injected module. Handle rights are the usual external set (query/read plus the writes the features need), so a protected client that strips handles will present as `Connect failed` rather than a crash.
- **Draw:** one WPF layered, click-through, topmost window sized to the client. Geometry is one `StreamGeometry` per entity for wireframe and hulls; text, pens and gradients are cached, and stale per-entity state is pruned every 10 s. Presentation is DWM-composited, roughly one frame behind a true `DirectComposition` swap chain.
- **Input:** aim writes the camera CFrame rotation directly, so it does not rely on `SendInput` surviving the client's raw-input filter; a relative `SendInput` path remains as a fallback if the camera write fails. Rage auto-fire centres the cursor on the aimed target and sends a synthetic click. Silent aim uses a low-level mouse hook. Windows marks synthetic clicks and moves as injected; a hardware HID bridge (KMBox/Arduino) or a signed kernel input driver sits below that flag, and neither is part of this build.
- **Not in this binary:** kernel-mode read drivers, vulnerable-driver loading, DMA/PCIe hardware, and injection into Discord/Steam/NVIDIA overlays. Those are separate products with separate detection surfaces; this binary stays in user mode so it can be audited and restored cleanly.

## Implementation and verification limits

The live adapter uses the supplied December 5 offsets (validated live on `version-a6be0dc9d0dd480e`). It opens Roblox with read/query rights and a write handle for FOV, speed, velocity, camera CFrame, lighting, humanoid fields and part sizes. It validates the VisualEngine → FakeDataModel → DataModel chain and requires a live Workspace before reading anything. Character geometry is cached per actor (33–120 ms by distance, configurable floor), health at ~7 Hz, bones at 16–66 Hz by distance, weapon every 500 ms, head look at 20 Hz, so a 15-player lobby does not re-read every part every frame. Every CFrame rotation is checked for orthonormality before it is written; teleports clear assembly velocity first, spin and anti-aim write at frame rate, the hitbox expander always scales the captured original and widens horizontally only, and rage flight is capped at 40 studs/s at 30 Hz. Speed and collision writes are skipped when the value is already in place. External process writes are visible to anti-cheat systems; 616WARE contains no injection, driver or bypass component.
