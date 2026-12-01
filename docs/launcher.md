# Launcher

Players download only `Fetih.exe` (`/indir` → `indir.fetihoyun.com/Fetih.exe`). It
installs the game, keeps it in line with the server's manifest and starts it.

- `src/Fetih.Patch`: manifest, publishing, the sync plan and downloads, `GameSetUp.ini`. Tested
  on any OS.
- `src/Fetih.Launcher`: the Windows exe. Win32 by P/Invoke, self-contained, trimmed, one file;
  builds on Linux and macOS. The window is the old Play screen (`Play/Main.bmp`, the pirate
  `MainS.bmp`, the Oyna button, the game's own minimize and close); the art comes from the old
  Turkish client (`--art`, default `.local/client/fo_3105`), not from git. DPI-aware: it scales the art
  itself.
- `tools/build/build.cs client` builds it into the client with `launcher.json` (`--url`, the
  production site; `--patch-url`, where patches live). `patch` puts `Fetih.exe` in the manifest's
  `launcher` entry and copies it to `download/`.

## What it does

- First start, from anywhere: installs to `%LOCALAPPDATA%\Programs\Fetih`, adds desktop and
  Start menu shortcuts and an uninstall entry under HKCU, starts from there.
- One launcher per user (mutex `Local\FetihLauncher`): another start brings the open window
  forward and exits.
- Every start: `{patch}/manifest.json`, then self-update when its own entry differs: download to
  `.launcher/launcher.next.tmp` (reused on retry), rename the running `Fetih.exe` to
  `Fetih.old.<pid>.exe` and the staged file into its place (retrying transient AV/file locks and
  rolling back on failure), start it with `--after <pid>` while the window still shows; it waits
  for the old one and cleans up `Fetih.old*.exe`. Logs go to `.launcher/launcher.log` (also
  reachable from Ayarlar). Then the files: sizes and times against
  `.launcher/state.json`, a hash only on a mismatch (all with "Dosyaları onar" or `--repair`).
  16 objects at a time, each streamed asynchronously with per-read stall timeouts into a temp
  file, verified, renamed with lock retries; a failure starts that file over (no resume: the
  biggest, `data.wdf`, is 176 MB compressed).
  Player-owned files (`PlayerOwnedFiles`) are fetched only when missing; files go only when the
  previous manifest had them. Then Oyna starts the manifest's `start` (`Conquer.exe`).
- Every start asks for the manifest quietly for about 30 s before the "Sunucuya ulaşılamadı" box.
- First sync: `ini/GameSetUp.ini` gets high quality, as `play.exe` set it. The screen is the
  client's own business (`client/patches.json`): always full screen at the display's current
  mode, whatever `[ScreenMode]` says, and again on a new resolution or scale. The game isn't
  DPI-aware (its dialogs come apart above 96 DPI), so it sees the screen after Windows'
  scaling. The game's resolution buttons are moved out of its setup window (`client/ini.json`)
  and Ayarlar has no size.
- `Conquer.exe`'s own restart runs `Fetih.exe`, it opens no web page on exit and doesn't ask
  for small fonts (`client/patches.json`).
- Ayarlar opens while syncing. Kare hızı writes `ini/Fetih.ini` (`FetihIni`, not in the manifest):
  the display's refresh rate by default, or 30, 60 and the common rates up to it; the game
  reads it on start.

## Testing from a Windows VM

Build the client pointing at the server or a local test build, serve the `--patch` folder at
`--patch-url`, then run `download/Fetih.exe` in the VM:

```bash
dotnet run tools/build/build.cs all --ip <ip> --url https://<domain> --patch-url https://<patch host>
```
