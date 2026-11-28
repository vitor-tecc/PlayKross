# Interface rebuild — 2026-11-16

Branch `claude/loving-brahmagupta-hp180a`, based on `main` at `d21b2a1`. Requested by the owner: rebuild the website and Windows app interfaces, keep every feature, add a few small extras, and keep the work on its own branch without merging to `main`.

Scope: presentation only. The room server, media signaling (`web/src/media`), capture, encoding, native plugin, room API and session handling are unchanged. No live capture, media server, AMD hardware or external-network test was run, so no pending M3 live-acceptance status changes.

## Design

One "night arcade" look for both interfaces, drawn from the mascot: page `#070A17`, blue `#6F8CFF`, gold `#FFD65A`, live red `#FF4D6D`. The logo and the PlayKross name are unchanged. This replaces the navy `#0E182A` / `#FFDE5A` / `#6A94C5` palette named in earlier reports.

**Website**

- Join page: mascot inside a rotating halo, gradient wordmark, three feature rows with icons, and a join card with a gradient edge.
- Room: streams are the stage; the sidebar orders browser sharing first, then your profile, then the people list. One broadcast fills the stage while keeping the whole 16:9 frame in the window; two to four use two columns; five or more use three columns on wide stages.
- Stream cards: a colored placeholder with the broadcaster's initial behind the center eye, a top bar with avatar, name, Live badge, delivered resolution/FPS and connection meter, and one row of controls. Focus mode keeps the large-plus-rail layout.
- Sharing panel: status headline with a phase icon, a switch for captured audio, gold Start and red Stop, and upload diagnostics open by default while live.
- Decorative motion (halo, floating mascot) runs only on the join page. In a room the backdrop is static and video overlays use no backdrop blur, to keep a room tab cheap beside a game. `prefers-reduced-motion` disables the remaining animations.

**Windows app**

- Same palette and rounded cards. Cards are numbered 1 Room, 2 What to share, 3 Quality, with Broadcast details under Room. Header keeps the Not in a room / In the room / Live pill and language picker; the bottom bar keeps Start/Stop and the status line.
- Every named control, click handler, automation id (`RoomLink`, `VideoSource`), button label and status text is unchanged, so `NativeUiProbe` and the localization lookups keep working.
- The title bar and the in-app viewer's playback notice use the new colors.

## Additions

Website:

- **Save snapshot** — saves the current frame of a playing stream as a PNG. Hidden in the in-app viewer, which cannot save downloads.
- **Picture in picture** — shown only where `document.pictureInPictureEnabled` is true; leaving or stopping the stream closes the floating window.
- **Connection meter** — four bars from the existing five-second playback sample (packet loss, ICE round trip, jitter). It is a summary of those fields, not a new measurement.
- **Room activity** — short notices when someone else joins, leaves, starts or stops sharing. Your own actions and the first snapshot after joining produce none. Notices disappear after five seconds or on click.
- **Live markers** — people who are broadcasting are tagged in the list; the top bar and the tab title show the number of live broadcasts.
- **Live timer** — the sharing panel counts how long this browser's broadcast has been live.
- **Remembered nickname** — the last nickname used to join or rename is offered on the join form in that browser (`localStorage` key `playkross-nickname`). Captured audio is still never remembered.
- Each person keeps one avatar color derived from their nickname.

Windows app:

- **Live timer** in the action bar while broadcasting. Applying sources and settings restarts capture and therefore the count.
- **Quality summary** chip (for example `1080p · 60 FPS · 15.0 Mbps`) that follows the resolution, frame-rate and bitrate controls.
- **Copy room link** shows "Copied" for two seconds, and a busy clipboard no longer raises an error.

Portuguese (BR) translations were added for every new string.

## Verification

- `npm test -- --run` in `web`: 16 files, 144 tests passed (137 existing, 7 new in `tests/RoomExtras.test.tsx`). `npm run build` (type check and production build) passed.
- Website checked in headless Chromium against a mocked room API and room hub, with a canvas standing in for received video: join (1600, 900 and 390 px wide, both languages), room grid with playing and idle streams, focus mode, playback diagnostics, single broadcast, empty room, the live sharing panel, and 390/360 px phones.
- Windows app: `PlayKross.App` and its referenced projects compiled with warnings as errors using .NET SDK 10.0.115 on Linux (`EnableWindowsTargeting`, package lock files left out). A script checked that every `StaticResource` is defined before use, every color/thickness/corner value is well formed, and every named control, handler and text key the code uses exists.

Not checked:

- **The Windows app was not run.** WPF cannot run on the Linux machine used here, so the new layout was compiled and statically checked but never seen on screen. Open it once on Windows at 1200×860 and 920×640 in both languages before relying on it.
- `dotnet test`, the PowerShell setup checks, the native tests and `Verify.ps1` were not run locally; the repository's Windows CI runs them on push.
- Snapshot and picture in picture against a real WebRTC stream, the in-app (WebView2) viewer with the new page, Firefox and Safari rendering, and any live broadcast.

## Follow-up: audio restrictions lifted — 2026-11-28

Requested by the owner, who accepts that audio they did not specifically pick may be captured.

- **System output with a window:** allowed. Before, it required sharing a display, and choosing a window switched audio off. It still captures everything the selected device plays, so other apps and Discord are included; the eligibility message says so.
- **Discord desktop app:** can be selected for Application audio, in both the managed policy and the native plugin (`AllowsApplicationAudioImage`). Its message warns that call participants' voices are included.
- **Kept:** PlayKross itself and `obs64.exe` are still refused as audio sources, and in-app room sound is still muted during system-output sharing. Both prevent an echo loop rather than unrequested audio.
- The native plugin changed; rebuild it (`./scripts/Build-Native.ps1 -Plugin`) or use a newly built package. An older plugin still refuses Discord.

Verified here: `PlayKross.Core.Tests` (102 passed) and the `BroadcasterModelTests`/`ObsMediaEngineTests` classes (63 passed) on Linux; the app builds. The native C++ test needs Windows and runs in CI. No live capture was tested.
