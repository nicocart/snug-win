<div align="center">

[简体中文](README.md) · **English**

<img src="Assets/snugwin-logo.png" width="128" alt="SnugWin Icon">

# SnugWin

**Make Your Remote Windows Native on Any Device**

Display and input enhancements for remote Windows PCs<br>A dedicated virtual screen for every device · Touch and desktop modes · App Library · In-App Auto Update

<p>Works with</p>
<p><a href="https://uuyc.163.com/"><img src="https://dl.zephyrxiang.com/snug/media/remote-uu.7b92201d.png" width="40" align="absmiddle" alt=""> <b>UU Remote</b></a>&emsp;&emsp;<a href="https://github.com/kunkundi/crossdesk"><img src="https://dl.zephyrxiang.com/snug/media/remote-crossdesk.0ffdb226.png" width="40" align="absmiddle" alt=""> <b>CrossDesk</b></a>&emsp;&emsp;<a href="https://www.asklink.com"><img src="https://dl.zephyrxiang.com/snug/media/remote-asklink.3cf3e6ce.png" width="40" align="absmiddle" alt=""> <b>AskLink</b></a></p>
<p><a href="https://github.com/rustdesk/rustdesk"><img src="https://dl.zephyrxiang.com/snug/media/remote-rustdesk.a7c33629.png" width="40" align="absmiddle" alt=""> <b>RustDesk</b></a> <sub>self-hosted</sub>&emsp;&emsp;<a href="https://www.todesk.com"><img src="https://dl.zephyrxiang.com/snug/media/remote-todesk.266ebfad.png" width="40" align="absmiddle" alt=""> <b>ToDesk</b></a>&emsp;&emsp;<a href="https://github.com/skyvense/snug-sunlogin"><img src="https://dl.zephyrxiang.com/snug/media/remote-sunlogin.2d91a469.png" width="40" align="absmiddle" alt=""> <b>Sunlogin</b></a> <sub>official port</sub></p>

[![Latest Release](https://img.shields.io/github/v/release/nicocart/snug-win?label=Release&color=blue)](https://github.com/nicocart/snug-win/releases/latest) [![CI](https://github.com/nicocart/snug-win/actions/workflows/ci.yml/badge.svg)](https://github.com/nicocart/snug-win/actions/workflows/ci.yml) [![Release Workflow](https://github.com/nicocart/snug-win/actions/workflows/release.yml/badge.svg)](https://github.com/nicocart/snug-win/actions/workflows/release.yml) ![Windows 10/11 x64](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078D6) ![.NET 10 LTS](https://img.shields.io/badge/.NET-10%20LTS-512BD4) [![MIT License](https://img.shields.io/badge/License-MIT-green)](LICENSE)

[Download](#-download) · [Quick Start](#-quick-start) · [Dedicated Screens](#-a-dedicated-screen-for-every-device) · [Two Modes](#-two-modes) · [Touch Mode](#-touch-mode) · [Desktop Mode](#-desktop-mode-no-black-bars-larger-text) · [Comparison](#-compared-with-alternatives) · [Limitations](#-known-limitations) · [Development](#-development)

<br>

<img src="https://dl.zephyrxiang.com/snug/media/hero-architecture.e4ceb0af.png" width="92%" alt="Diagram: SnugWin creates a dedicated virtual screen for each phone, tablet, and computer, delivered through a remote desktop app to fill each device">
<p><sub>▶ <a href="https://dl.zephyrxiang.com/snug/media/phone-demo.a97e46d1.mp4">Watch the HD demo video</a> (visual previews are sourced from upstream <a href="https://github.com/zephyr4123/snug">Snug</a>; SnugWin replicates the same interaction model natively on Windows 10/11)</sub></p>

</div>

<img src="https://dl.zephyrxiang.com/snug/media/notice-banner-en.13941f63.png" width="100%" alt="Announcements">

| Date | Announcement |
| :--- | :--- |
| **2026‑12‑31** | **v1.11.2 · Window ownership and display recovery**. Only one screen follows a replacement window. Canceling a save prompt restores close-button interception. If desktop setup fails after creation, disable and re-enable the affected screen. After the last screen is removed, SnugWin can warn about unusual Windows notification scaling. Thanks to UTZSTG (#15, #16) and zephyr4123 (Snug v2.17.3). |
| **2026‑12‑29** | **v1.11.1 · Panel retirement, rotated geometry and settings fixes**. Touch and Desktop panels close before display retirement. Owned virtual displays recognize resolution steps, fill windows and fit dialogs in their observed orientation. Fixes resolution-window initialization (#13), Fit remote dropdown refresh (#14), and transient unreadable UU UIA state (#11). Persistently unreadable state still expires after at most 10 seconds of cached data. Thanks to UTZSTG (#13/#14), xiongying524 (#11), and upstream ariskmliu (#74) and longhaoleo (#97). Unattributed physical display rotation is preserved, never forcibly reversed; the new paths have not been tested on hardware. |
| **2026‑12‑26** | **v1.11.0 · Multi-monitor recovery, full screen and physical display gestures** |
| **2026‑12‑18** | 🔧 **CrossDesk 1.7.12+** — SnugWin recognizes the new log format, ignores stale session events and no longer reports a disconnect when you reopen the CrossDesk window. Thanks to aquafeeel for [PR #10](https://github.com/nicocart/snug-win/pull/10). |
| **2026‑12‑10** | 🔧 **RustDesk 1.5.4+ compatibility (#90)**: drops local IPC probing in favor of chronological log-merge presence detection supporting both 1.5.3 and 1.5.4+/1.5.5; see [Known Limitations](docs/limitations.en.md#rustdesk-self-hosted) |

[All announcements →](docs/announcements.en.md)

- **Full screen (铺满整屏)** uses the phone or tablet aspect ratio without toolbar or safe-area margins. Choose it under Fit remote after hiding the UU toolbar to avoid overlap. UU margins remain the default. Portrait ratios up to 3:1 use narrower maximum widths to stay within 2160 × 4320 pixels.
- **Physical display gestures** are off by default. Enable them in gesture settings or the tray. With the master switch on and a live connection, SnugWin handles Windows-marked injected events and leaves local hardware mouse input alone. Gestures stop on disconnect and resume on reconnect. Swipe to scroll. Hold for half a second before dragging to select text or move windows (UU and non-Android CrossDesk only, unsupported on AskLink, RustDesk, ToDesk and Android CrossDesk). Turn this off for remote mouse use.
- **Multi-monitor recovery** keeps the primary at the origin and moves newly added virtual displays together with restored displays when needed. Windows keeps its layout if restoring it would break pointer access between physical displays along shared edges.

v1.11.2 adapts the window fixes from [Snug v2.17.3](https://github.com/zephyr4123/snug/releases/tag/v2.17.3) to Windows. A replacement window stays with one screen. SnugWin skips windows that another screen still needs to restore, windows being closed and apps that are quitting. Outside a remote session, a resident primary or prepared screen leaves newly opened windows alone. After a save prompt closes, SnugWin checks the window again before intercepting its close button.

If desktop setup keeps failing, turn the affected screen off and back on in Settings → Multi-Screen. SnugWin keeps its ID for removal and blocks new app launches and window moves to that screen. The [notification scaling check](docs/limitations.en.md#general) only displays a warning and logs DPI values.

v1.11.1 includes Windows-applicable fixes from upstream [v2.17.1](https://github.com/zephyr4123/snug/releases/tag/v2.17.1) / [v2.17.2](https://github.com/zephyr4123/snug/releases/tag/v2.17.2): Touch and Desktop screens close their App Library, home bar and screenshot panels before retirement and wait for the UI to finish. Owned virtual displays use their observed orientation to recognize and switch resolution steps, fill windows and fit attached dialogs; returning to the original orientation keeps the same step. If another display changes orientation during a topology operation, SnugWin logs both angles, leaves its mode and windows alone, and skips relative layout recovery for that operation. Windows cannot reliably attribute that change to the system, a remote client or the user, so physical displays are not rotated automatically. See the [announcements](docs/announcements.en.md).

🤝 **Our position**: SnugWin is an independent community project with no commercial ties to UU Remote, CrossDesk, AskLink, RustDesk, or ToDesk. UU Remote has moved multi-display and virtual display features to VIP; whether to subscribe depends on your own needs, and there is no need to subscribe just for SnugWin. Its remote integration is a plug-and-play adapter layer, so pull requests adding other remote apps and forks are welcome (see [Development](#-development)).

> Faithfully follows the product design, per-remote Fit remote (`适配远控`) viewport sizing, Touch-mode auto-stepping for attached Open/Save dialogs, CrossDesk 1.7.8 per-connection discovery & Android gestures, RustDesk 1.5.4+ log-based session detection, per-screen Touch/Desktop mode switching, split Phone/Tablet zoom tiers, App Library recent-use sorting & pinning, multi-display relative layout restoration, snapshot-consistent multi-screen batch retirement, and state machines of upstream [**zephyr4123/snug**](https://github.com/zephyr4123/snug) (`v2.17.3`, MIT License), engineered natively for **Windows 10 / 11 + NetEase UU Remote / CrossDesk / AskLink / RustDesk (self-hosted) / ToDesk**.

---

## 📥 Download

<img src="Assets/snugwin-logo.png" width="88" align="left" alt="SnugWin Icon">

**SnugWin for Windows** [![Latest Release](https://img.shields.io/github/v/release/nicocart/snug-win?label=Release&color=blue)](https://github.com/nicocart/snug-win/releases/latest)<br>Supports Windows 10 (2004+) / Windows 11 x64, built on .NET 10 LTS + WPF<br>Built and verified automatically via GitHub Actions with SHA-256 checksums, [Go to Releases](https://github.com/nicocart/snug-win/releases/latest)

<br clear="left">

| Asset | Audience | Description |
| :--- | :--- | :--- |
| **`SnugWin-vX.Y.Z-win-x64-setup.exe`** | **Recommended (Installer)** | Inno Setup installer bundling .NET 10 runtime, verified driver setup, shortcuts, and optional autostart |
| `SnugWin-vX.Y.Z-win-x64-selfcontained.zip` | Portable (No Install) | Self-contained .NET 10 runtime + bundled `driver\`; unzip, one-click install driver in-app, and enjoy SHA-256 hot updates |
| `SnugWin-vX.Y.Z-win-x64-frameworkdependent.zip` | Minimal Size | Bundled `driver\`; requires [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) |
| `virtual-display-driver-0.3.1-x64.zip` | Standalone Driver (Optional) | Standalone virtual display driver + `install-driver.cmd` (already bundled inside `setup.exe` and portable zips) |
| `checksums.txt` | Integrity Check | SHA-256 hashes for all release assets |

> SnugWin runs only on the Windows host being controlled; your phone, tablet, or second laptop only needs UU Remote, CrossDesk, AskLink, RustDesk (self-hosted server), or ToDesk.

---

## 🚀 Quick Start

| Step | <img src="https://dl.zephyrxiang.com/snug/media/remote-uu.7b92201d.png" width="20" align="absmiddle" alt=""> UU Remote (GameViewer) | <img src="https://dl.zephyrxiang.com/snug/media/remote-crossdesk.0ffdb226.png" width="20" align="absmiddle" alt=""> CrossDesk | <img src="https://dl.zephyrxiang.com/snug/media/remote-asklink.3cf3e6ce.png" width="20" align="absmiddle" alt=""> AskLink | <img src="https://dl.zephyrxiang.com/snug/media/remote-rustdesk.a7c33629.png" width="20" align="absmiddle" alt=""> RustDesk (Self-Hosted) | <img src="https://dl.zephyrxiang.com/snug/media/remote-todesk.266ebfad.png" width="20" align="absmiddle" alt=""> ToDesk |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **1. Setup** | Launch SnugWin & [UU Remote](https://uuyc.163.com/) | Install [CrossDesk](https://github.com/kunkundi/crossdesk) (Windows `1.7.8+` recommended), enable **Keep Screens Ready ("提前准备虚拟屏")** under **Settings → Multi-Screen** (no restart needed on `1.7.8+`; legacy `< 1.7.8` fallback still supported), and set **Fit remote ("适配远控")** to **CrossDesk** | Launch SnugWin & [AskLink](https://www.asklink.com); enabling **Keep Screens Ready** is recommended and set **Fit remote** to **连连控 (AskLink)** | Install [RustDesk](https://github.com/rustdesk/rustdesk) on Windows & phone, enter your self-hosted ID server & Key, and set **Fit remote** to **RustDesk** | Install [ToDesk](https://www.todesk.com) on Windows & phone, and set **Fit remote** to **ToDesk** |
| **2. Connect** | Connect from your device; virtual screen appears automatically | Pre-created screens are ready immediately (without Keep Screens Ready, reconnect within **15 seconds** on `1.7.8+`) | Connect from your device (or reconnect within **15 seconds** if Keep Screens Ready is off) | Connect from your device; virtual screen is created automatically | Connect from your device ("进入桌面"); virtual screen is created automatically |
| **3. Pick Screen** | Select the Snug screen in UU Remote's display switcher | Select the Snug screen in CrossDesk's display menu | Switch monitors in AskLink's control panel and pick the last entry | Open the toolbar display menu and pick the last entry (menu shows numbers only) | Switch displays under **「屏幕」 (Screen)** in the toolbar and pick the last entry (menu shows numbers only) |
| **4. Input Mode** | Works out of the box | Tap **Relative Mouse** in the floating menu to switch to **Absolute Mouse** (`CSDM` privacy touch passthrough supported); tap **Hide mouse** after connecting | Switch mobile input mode to **Touch** on connection; hold ~0.5s then drag to scroll | Tap the hand icon in RustDesk's toolbar and select **Touch mode** (remembered); swipe scrolls, long-press right-clicks, drag text selection unavailable | Keep the default **Touch** mode; hold ~0.5s then drag to scroll, two-finger tap to right-click |
| **5. End / Switch** | Windows restore cleanly on disconnect; use 「屏幕设置」 anytime | Same; on Android drag text selection is unavailable—see [Touch Mode](#-touch-mode) & [Known Limitations](docs/limitations.en.md) | Same; see [Known Limitations](docs/limitations.en.md) for reconnect timing | Same; see [Known Limitations](docs/limitations.en.md) and [Self-hosted server](https://github.com/zephyr4123/snug/blob/main/docs/remotes/rustdesk/self-hosted.md) (Chinese) | Same; see [Touch Mode](#-touch-mode) & [Known Limitations](docs/limitations.en.md) |

- **Self-hosted RustDesk only**: Official public servers are overseas and slow from mainland China; see [Self-hosted server](https://github.com/zephyr4123/snug/blob/main/docs/remotes/rustdesk/self-hosted.md) (Chinese) and [docs/limitations.en.md](docs/limitations.en.md).

---

## 📐 A Dedicated Screen for Every Device

Remote clients normally downscale your entire Windows desktop, causing black bars and tiny text. Using `virtual-display-rs`, SnugWin creates up to **4** dedicated per-device virtual screens matching your client's aspect ratio; interaction style is controlled independently per screen by its [mode](#-two-modes).

| Screen | Proportions and Size | Default Mode |
| :--- | :--- | :--- |
| Phone · portrait / landscape | Calculated per model and the picture area of the remote app chosen in **Fit remote** | Touch |
| Tablet · landscape / portrait | Calculated per model and the picture area of the remote app chosen in **Fit remote** | Touch |
| Computer · landscape | Matches external monitor resolution pixel for pixel | Desktop |

- **Per-Screen Controls**: Enable/disable independently (up to 4), choose from 785 phones / 46 tablets / desktop presets or custom ratios, set **Fit remote** (`适配远控`, defaults to UU Remote; keeps black bars to a minimum for CrossDesk / AskLink / RustDesk / ToDesk with immediate live effect from Settings or on-screen Screen Settings), rename displays (takes effect on next connection), adjust live resolution without dropping connection, toggle Touch/Desktop mode on the fly, or set a resident Main Screen.
- **Optional `fixedNativePixels` (Portrait Phone)**: Add `"fixedNativePixels": true` in `%LocalAppData%\SnugWin\config.json` to pin portrait screens (e.g. `1440 × 3200`) against minimum-width stepping.

---

## 🔀 Two Modes

Every configured virtual screen can toggle between **Touch** and **Desktop** mode at runtime, completely independent of its device category:

| | ✋ Touch Mode | 🖥 Desktop Mode |
| :--- | :--- | :--- |
| **Best for** | Phones and tablets operated by finger or stylus | Laptops/desktops, or tablets/phones with keyboard & mouse |
| **Windows** | One window fills the entire screen | Multiple windows arranged freely at native size, no black bars |
| **Input** | Single-finger swipe scrolling · long-press selection · long-press right-click | Native mouse/keyboard input with zero gesture interception |
| **Text Size** | Auto-zoom for terminals & code editors (Phone default `+2`, Tablet default `0`) | Unchanged; press `Ctrl + +` / `Ctrl + -` in apps when needed |
| **App Library** | Full-screen home overlay with Bottom Home Bar | Slim left-edge tab pill opening a floating App Library |
| **Screenshots** | Raw window capture to clipboard + 8-handle crop | Native desktop workflow |
| **Default for** | Phones, tablets | Computers |

Switch instantaneously from **three places** without reconnecting: Settings screen cards, 「屏幕设置」 (Screen Settings) on Touch screens, or 「切换到触摸模式」 at the top of the Desktop App Library. Existing windows return safely to your physical monitor and display width resets to base width before switching.

---

## ✋ Touch Mode

- **App Library**: Shows running apps & windows across all displays (minimized and full-screen included) ordered most recently used first (`Alt+Tab`) and frozen per view while open, an All Apps grid, Pinyin initial search (e.g. `bwl` / `jsb`), and responsive portrait/two-column landscape layout.
- **Pinning & Window Controls**: Pill action buttons **「置顶 / 已置顶」** (Pin), **「新窗口」**, **「退出」**, **「正在显示」** badge, **「‹ App 名」** return pill, and **「屏幕设置」** (housing mode switch, model, Fit remote, resolution, Cancel Main Display, Exit This Screen with in-place confirmation, and the 4-row 「两种模式」 comparison view). Pinned apps stay grouped at the top in Running, All, and the two-column landscape sidebar in pin order.
- **Split Zoom Tiers**: Supports `WindowsTerminal.exe`, `wt.exe`, `wezterm-gui.exe`, `alacritty.exe`, `mintty.exe`, `Code.exe`, `Code - Insiders.exe`, `Cursor.exe`, `Windsurf.exe`, and `Zed.exe`. Phone (`+2` default) and Tablet/Computer-in-Touch (`0` default) keep separate remembered overrides in `zoom.json`. Unsupported apps show an in-place explanation linking to the **「调整字号」** page (using Windows `Ctrl + +` / `Ctrl + -` shortcuts).
- **Native Gestures & Screenshots**: Translates remote touch injection into 60fps smooth scrolling, text-selection copy/paste/delete floating toolbar, long-press right-click, and raw-pixel window screenshot cropping onto the Windows clipboard. Required mobile settings: CrossDesk **Absolute Mouse** with the virtual mouse hidden (`Hide mouse`), AskLink **Touch**, RustDesk **Touch mode** (one-finger swipe scrolls smoothly and ~0.5s hold sends right-click; drag text selection is unavailable on RustDesk and CrossDesk Android, where a ~0.4s hold sends right-click without sending the following drag), ToDesk **Touch mode** (default; one-finger swipe pans locally so hold ~0.5s then drag to scroll, and two-finger tap to right-click because long-press sends nothing on iPhone and a click on Android).
- **Minimum Width & Attached Dialog Stepping**: When an app enforces a wider minimum width or opens an attached modal/file dialog (such as Open/Save panels) wider than the current screen, SnugWin automatically steps up to the narrowest width that holds it and steps back cleanly once the dialog shrinks or closes.

---

## 🖥 Desktop Mode (No Black Bars, Larger Text)

Sized to your controlling laptop, desktop, or keyboard-docked tablet so black bars disappear and UI stays sharp and readable.
Open the floating App Library from the slim left-edge tab to switch windows (`「此屏幕」`), move windows over from your primary display or other screens (`「其他位置」` showing `"位于内建屏幕"` / `"位于「Screen Name」"` with `"移到此屏幕"`), or open windowless/closed apps—ordered pinned-first and recently-used (`Alt+Tab`) while remaining frozen until closed. Right-click any row or All-Apps tile to **Pin / Unpin** (`置顶 / 取消置顶`, shared with Touch mode); pinned apps show `「已置顶」` in subtitles and group at the top of the All Apps grid. Switch directly back to Touch mode via the header button, and see the bottom `Ctrl + + / Ctrl + -` reminder.

---

## 🆚 Compared with Alternatives

| Approach | Limitation | SnugWin |
| :--- | :--- | :--- |
| **AI Assistant Remote Control** | Locked to a single chat pane or CLI wrapper | Controls every real native Windows app, terminal, and IDE |
| **UU Remote Built-in Terminal** | Isolated session separated from your desktop workspace | Resumes your live local terminals and IDE windows directly |
| **Hardware Dummy Plugs / Basic VDDs** | Static resolution, black bars across devices, no touch translation or App Library | Dedicated screen per device, runtime Touch/Desktop modes, App Library & native gestures |

---

## 📦 Install & Update

### Option 1: One-Click Installer (Recommended)
Run `SnugWin-vX.Y.Z-win-x64-setup.exe`. Bundles .NET 10 runtime, SHA-256 verified `virtual-display-rs` 0.3.1 setup (`%ProgramData%\SnugWin\driver-ownership.json` protects existing user-installed drivers), shortcuts, and Task Scheduler autostart.

### Option 2: Portable Zip
Extract `SnugWin-vX.Y.Z-win-x64-selfcontained.zip`, launch `SnugWin.App.exe`, install the bundled driver in-app if needed, and update cleanly in-app via SHA-256 verified GitHub Releases.

---

## 🔒 Isolation & Restoration

- **Never touches physical monitors**: All operations affect only SnugWin-created virtual screens (`OwnedDisplayBook`).
- **Crash-safe ledger**: Original window positions, states, and zoom deltas persist in `%LocalAppData%\SnugWin\`; startup recovery scans all pending screen and brought records automatically.
- **Strict local privacy**: Telemetry-free; all logs, configs, and clipboard captures stay strictly on your local PC.

---

## 🚧 Known Limitations

See the full general and per-remote-app reference in [docs/limitations.en.md](docs/limitations.en.md).

---

## 🔧 Development

* **Stack**: C# / `.NET 10 LTS` / WPF (`PerMonitorV2`) + `Win32 / UIAutomation / CCD / WH_MOUSE_LL` + `Inno Setup 6`
* **Architecture**: `SnugWin.Core` (`DeskCore`, `TouchDesk`, `DesktopDesk`, `ScreenSet`, `ScreenBehavior`, `ZoomSteps`) → `SnugWin.Windows` (`PhoneDisplayService`, CCD layout restore, hooks, UU/CrossDesk/AskLink/RustDesk/ToDesk sensing) → `SnugWin.App` (light/dark adaptive WPF UI)

```powershell
dotnet build SnugWin.sln -c Release -warnaserror
dotnet test SnugWin.sln -c Release --no-build
```

See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for attributions.

---

## 🙏 Acknowledgments

Thanks to [@UTZSTG](https://github.com/UTZSTG) for retaining a newly created display after a setup failure [#15](https://github.com/nicocart/snug-win/pull/15) and for the notification DPI check [#16](https://github.com/nicocart/snug-win/pull/16). Thanks to [@zephyr4123](https://github.com/zephyr4123) for the window ownership and save prompt fixes in Snug v2.17.3.

Thanks to yupeng for upstream [PR #94](https://github.com/zephyr4123/snug/pull/94), which keeps external displays reachable when adding or removing virtual displays.

* [**NetEase UU Remote (GameViewer)**](https://uuyc.163.com/) for reliable low-latency remote access.
* [**zephyr4123/snug**](https://github.com/zephyr4123/snug) (MIT License · AoyamaShou, zephyr4123, and upstream contributors including Nexmoe, 李小双, 11ze, rangerTao, wenghaoping #80, and issue feedback from mingtian886 #75/#62/#68/#89, willimxp #69, and xiaoyouxy #90) for the original product design, Fit remote viewport model, CrossDesk 1.7.8 per-connection & Android gesture design, RustDesk 1.5.4+ log-based presence design, Touch/Desktop mode model, dual-tier zoom architecture, multi-remote adapter designs, state machines, and media assets.
* [**CrossDesk**](https://github.com/kunkundi/crossdesk) (GPL-3.0) for free open-source remote access; SnugWin interfaces strictly via observable behavior and contains none of its code.
* [**RustDesk**](https://github.com/rustdesk/rustdesk) (AGPL-3.0) open-source remote desktop software; SnugWin interfaces strictly via observable behavior and local log/interface inspection and contains none of its code.
* [**MolotovCherry/virtual-display-rs**](https://github.com/MolotovCherry/virtual-display-rs) (MIT License) for Windows IddCx virtual display driver & named-pipe IPC.
* **Contributors**: [@WilliamLambertCN](https://github.com/WilliamLambertCN) (PR #1), [@Jym2004](https://github.com/Jym2004) (PR #2), [@orion-wh](https://github.com/orion-wh) (PR #3), and [@NineNightMeow](https://github.com/NineNightMeow) (PR #4).

---

## ⭐ Star History

<p align="center"><a href="https://www.star-history.com/#nicocart/snug-win&Date"><picture><source media="(prefers-color-scheme: dark)" srcset="https://api.star-history.com/svg?repos=nicocart/snug-win&type=Date&theme=dark"><source media="(prefers-color-scheme: light)" srcset="https://api.star-history.com/svg?repos=nicocart/snug-win&type=Date"><img src="https://api.star-history.com/svg?repos=nicocart/snug-win&type=Date" width="80%" alt="SnugWin GitHub Star History"></picture></a></p>

## 📄 License

[MIT](LICENSE) © 2026 AoyamaShou · zephyr4123 · nicocart
