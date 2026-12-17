<p align="center">
  <img src="docs/icon.png" width="96" alt="Nipsis icon">
</p>

# Nipsis

**Nipsis** (Νίψις, "washing") is a free, open-source PC cleaning and care app for Windows 10 and 11, in Greek and English.
It brings ten everyday maintenance tools together in one window (every list has Select all / Select none), in the spirit of Glary Utilities, with the
emphasis on doing nothing risky: every change can be undone or goes to the Recycle Bin, unless you clearly ask for
permanent deletion.

## Tools

| Group | Tool | What it does |
|---|---|---|
| Clean up | **Disk Cleaner** | Temporary files (only older than a day), thumbnail cache, Windows Update downloads, Delivery Optimization, error reports, memory dumps (*.dmp), shader caches, the Recycle Bin, NVIDIA app update downloads (ota-artifacts), developer caches (NuGet packages, pip, uv's download cache, `.cache` with AI models kept apart) and the caches of Chrome, Edge, Brave, Vivaldi, Opera and Firefox. You can add your own folders and files too (system and main personal folders are refused). History, passwords and cookies are never touched; a browser has to be closed before its cache is cleaned. |
| Clean up | **Shortcuts Fixer** | Finds shortcuts on the desktop, in the Start menu and in Quick Launch whose program or file no longer exists. Folder names in any language (e.g. Greek) are read correctly; shortcuts to network places, USB sticks and installer shortcuts are never reported. Removed shortcuts go to the Recycle Bin. |
| Speed up | **Startup Manager** | Programs that start at sign-in (Run keys and Startup folders), scheduled tasks that run at startup or sign-in, and services that start automatically. Programs switch exactly like in Task Manager, tasks like in Task Scheduler, services with their old start type remembered, so everything can be undone. Microsoft's own entries are hidden unless you ask for them. Shows the publisher and flags entries whose file is missing. |
| Speed up | **Context Menu Manager** | Right-click menu entries of files, folders, folder background and drives. Commands are hidden with `LegacyDisable`, shell extensions through Windows' "Blocked" list; nothing is deleted. Windows' own entries are hidden unless you ask for them. |
| Speed up | **Software Update** | Lists newer versions of your installed programs through **winget** and installs them quietly, one by one or all at once. Works on English and translated (e.g. Greek) Windows. |
| Privacy | **File Shredder** | Overwrites files with the method you choose (Quick 1 pass, Zeros, DoD 5220.22-M 3 passes, DoD ECE 7 passes, Gutmann 35 passes), renames them randomly, cuts them to zero length and deletes them. Links are only removed, never written through. Drive roots, Windows, Program Files and the main personal folders are refused. |
| Privacy | **File Encrypter** | AES-256-GCM with a password (PBKDF2-SHA256, 600,000 rounds). Each 1 MB piece is authenticated, so a wrong password or a changed/cut file is always detected. Encrypted files end in `.nipsis` and keep their original name inside. Optional shredding of the originals. |
| Files | **Disk Space Analyzer** | Folder tree with sizes and percentages, the 200 largest files and space per file type, for a whole drive or any folder. |
| Files | **Duplicate Files Finder** | Files with exactly the same content (size, then the first 64 KB, then SHA-256 of the whole file). The oldest copy of each group stays; the others go to the Recycle Bin. |
| | **Self-update** | Checks GitHub Releases at start (can be turned off), shows what is new and installs the update after checking its SHA-256. |

Nipsis writes to the disk only when you change something (settings are saved only when they actually change), which
keeps SSD wear to a minimum.

## Downloading tools

Any external tool Nipsis downloads is always kept in a **`tools`** folder next to `Nipsis.exe`
(for example `C:\Program Files\Nipsis\tools`), never in your profile or a temporary folder. Tools found there are used
first (e.g. a `winget.exe` placed there). The folder is removed when Nipsis is uninstalled. *Settings → Open the tools
folder* opens it.

## Installing

Download from [Releases](https://github.com/polemarxos/Nipsis/releases/latest):

- **`Nipsis-Setup-x.y.z.exe`** – installer (recommended).
- **`Nipsis-win-x64.zip`** – standalone `Nipsis.exe`, nothing to install, no .NET needed.

Nipsis asks for administrator rights, because cleaning Windows' folders and changing startup and right-click
entries for all users needs them. Because of that, files are dropped onto Nipsis with the old Windows method
(WM_DROPFILES), which still works from Explorer into an administrator window.

## Building

Requires the .NET 10 SDK.

```
dotnet build Nipsis/Nipsis.vbproj
dotnet test tests/Nipsis.Tests/Nipsis.Tests.vbproj
```

On Linux/macOS add `-r win-x64 -p:EnableWindowsTargeting=true` to the build (the tests run anywhere).
The icon is drawn by `python tools/make_icon.py` (needs `pip install cairocffi pillow`).

### Releases

Every push to `main` builds and tests the app on GitHub Actions. When `<Version>` in `Nipsis/Nipsis.vbproj` has no
release yet, the workflow publishes one by itself with the installer, the zip and `SHA256SUMS.txt`; the release text is
that version's section of `CHANGELOG.md`.

To sign releases (recommended), run `dotnet run tools/NewSigningKey.cs`, put the private key in the repository secret
`UPDATE_SIGNING_KEY` and the printed public key in `UpdateSigningKey` in `Nipsis/Core/Updater.vb`. From then on,
installed copies only accept signed updates.

## License

MIT – see [LICENSE](LICENSE).
