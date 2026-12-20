<p align="center">
  <img src="docs/icon.png" width="96" alt="Nipsis icon">
</p>

# Nipsis

**Nipsis** (Νίψις, "washing") is a free, open-source PC cleaning and care app for Windows 10 and 11, in Greek and
English, with a light and a dark theme. It brings everyday maintenance into one window, in the spirit of Glary
Utilities, and avoids anything risky: changes can be undone, deleted folders go to the Recycle Bin, registry entries
are backed up before they are removed, and nothing permanent happens without asking first.

## Screenshots

| | |
|---|---|
| ![Disk Cleaner](docs/screenshots/1-disk-cleaner.png) | ![Uninstall Manager](docs/screenshots/2-uninstall-manager.png) |
| ![Drive Health](docs/screenshots/3-drive-health.png) | ![Windows Repair](docs/screenshots/4-windows-repair.png) |

## What it does

### Clean up

| Tool | What it does |
|---|---|
| **Disk Cleaner** | Frees space from temporary files (only older than a day), the thumbnail cache, Windows Update downloads, Delivery Optimization, error reports, memory dumps (`*.dmp`), graphics shader caches and the Recycle Bin; NVIDIA app update downloads (`ota-artifacts`); developer caches (NuGet packages, pip, uv's download cache, `.cache` with AI models kept apart); and the caches of Chrome, Edge, Brave, Vivaldi, Opera and Firefox (a browser has to be closed first; history, passwords and cookies are never touched). You can add your own folders and files and edit them later: which files to delete (e.g. `*.tmp|*.log`) and which to keep, this folder and/or its subfolders, only files older than N days, whether to remove folders left empty, and whether to send the files to the Recycle Bin instead of deleting them. A whole drive (e.g. `C:\` with `*.dmp`) or a system folder can be searched too, but only for file types you name: every file, and program, system and personal file types (exe, dll, sys, documents, pictures...) are refused there, and no folders are removed. A file found by two items is counted once. After Analyze, Show files (or a double-click) lists every file an item would delete, with search and Save list; unticked files are kept. |
| **Shortcuts Fixer** | Finds shortcuts on the desktop, in the Start menu and in Quick Launch whose program or file no longer exists, in folders with names in any language. Shortcuts to network places, USB sticks and installer shortcuts are never reported. Removed shortcuts go to the Recycle Bin. |
| **Uninstall Manager** | Programs with their icons, publisher, install date, size, version and when they were last used, in lists: All programs, Recently installed, Large programs, Rarely used, Windows apps (Store), Windows updates and System components, with a "New!" mark for programs installed in the last week and a details panel. Sizes that programs do not report are measured from their folder. Uninstall runs the program's own uninstaller (or several, with Batch uninstall) and then looks for leftover folders and registry keys. Force uninstall removes a broken program whose uninstaller fails; Remove entry takes an already-gone program off the list. Folders go to the Recycle Bin and registry keys are saved as .reg files before they are deleted. |

### Speed up

| Tool | What it does |
|---|---|
| **Startup Manager** | With each program's icon. Programs that start at sign-in (Run keys and Startup folders), scheduled tasks that run at startup or sign-in, and services that start automatically. Programs switch like in Task Manager, tasks like in Task Scheduler, and services remember their old start type, so everything can be undone. Microsoft's own entries are hidden unless you ask for them. |
| **Context Menu Manager** | Right-click menu entries of files, folders, folder background and drives. Commands are hidden with `LegacyDisable`, shell extensions through Windows' "Blocked" list; nothing is deleted. |
| **Software Update** | Newer versions of your installed programs through **winget**, installed quietly one by one or all at once. Select a program (or right-click it) to ignore it for good ("Ignore program") or skip one version; "Show ignored" and "Stop ignoring" bring them back. Microsoft programs (runtimes, Visual C++, .NET) are hidden by default; untick "Hide Microsoft" to see them. Failures are explained in plain words. |

### Health and repair

| Tool | What it does |
|---|---|
| **Windows Repair** | Windows' own check and repair tools with their output shown live: DISM CheckHealth, ScanHealth and RestoreHealth, SFC /scannow, CHKDSK /scan of the Windows drive, and the component store analysis and cleanup (old versions of updated Windows parts, without `/ResetBase`, so installed updates stay installed). Ticked items run one after the other; each result is explained. |
| **Drive Health** | For every drive: Windows' health verdict, temperature, how much of an SSD's rated life is left, total data written and read, power-on time and errors the drive could not correct (uncorrectable reads, reallocated, pending and unreadable sectors). Read from Windows' storage view, the NVMe health log of NVMe drives and the SMART attributes of SATA drives. Nothing on the drives is changed. |

### Files

| Tool | What it does |
|---|---|
| **Disk Space Analyzer** | Folder tree with sizes and percentages, the 200 largest files and space per file type, for a whole drive or any folder. |
| **Duplicate Files Finder** | Searches the folders or whole drives you choose (kept for next time). By default files match by exactly the same content (size, then the first 64 KB, then SHA-256 of the whole file); in Options you can also match by name, size and modified time, skip small files, search subfolders or not, look only at chosen file types (pictures, music, videos, documents, archives, programs, or your own extensions) and skip folders. A second mode finds **similar pictures**: the same photo resized, saved with more compression, rotated or converted to another format, by comparing how the pictures look (a 64-bit fingerprint of a 9×8 grey thumbnail) rather than their bytes; the best copy (most pixels) stays unticked and a preview shows the selected picture. "Select all" ticks every copy except the oldest one of each group; ticked copies go to the Recycle Bin. |

Every list has **Select all / Select none** and can be sorted by clicking a column header. Nipsis writes to the disk
only when something changes, which keeps SSD wear to a minimum.

### Settings backup and debug log

Settings has **Export settings** and **Import settings**: one .json file with everything you set in Nipsis (language, theme, ticks, your own cleaner items, duplicate finder folders and options, ignored updates, hidden entries, the start types of services you turned off). Importing replaces the current settings and restarts Nipsis.

**Copy debug log** copies Nipsis's log (with its version and the Windows version) so it can be pasted into a bug report; **Open log folder** shows the file.

## Updates of Nipsis itself

At start Nipsis checks GitHub Releases for a newer version (this can be turned off in Settings). When there is one, the
update window opens with what's new, and an "Update to ..." button stays at the bottom left. The update is downloaded, its SHA-256 is checked against the release, and it
installs quietly and starts the new version.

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
