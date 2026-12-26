<p align="center">
  <img src="docs/icon.png" width="96" alt="Nipsis icon">
</p>

# Nipsis

**Nipsis** (Νίψις, "washing") is a free, open-source PC cleaning and care app for Windows 10 and 11, in Greek and
English, with a light and a dark theme. It brings everyday maintenance into one window and avoids anything risky:
changes can be undone, deleted files and folders go to the Recycle Bin, registry entries are backed up before they are
removed, and nothing permanent happens without asking first.

## Screenshots

| | |
|---|---|
| ![Disk Cleaner](docs/screenshots/1-disk-cleaner.png) | ![Uninstall Manager](docs/screenshots/2-uninstall-manager.png) |
| ![Drive Health](docs/screenshots/3-drive-health.png) | ![Windows Repair](docs/screenshots/4-windows-repair.png) |

## What it does

### Clean up

**Disk Cleaner**
- Frees space from temporary files (only older than a day), the thumbnail cache, Windows Update downloads, Delivery Optimization, error reports, memory dumps (`*.dmp`), graphics shader caches and the Recycle Bin.
- Also NVIDIA app update downloads (`ota-artifacts`), developer caches (NuGet packages, pip, uv's download cache, `.cache`, with AI models as a separate item) and the caches of Chrome, Edge, Brave, Vivaldi, Opera and Firefox. A browser has to be closed first; history, passwords and cookies are never touched.
- **Your own items:** add folders or files and edit them later — which files to delete (e.g. `*.tmp|*.log`) and which to keep, this folder and/or its subfolders, only files older than N days, remove folders left empty, and send to the Recycle Bin instead of deleting.
- A **whole drive** (e.g. `C:\` with `*.dmp`) or a system folder can be searched too, but only for file types you name; program, system and personal file types are refused there and no folders are removed.
- After **Analyze**, **Show files** (or a double-click) lists every file an item would delete, with search and *Save list*; untick a file to keep it. A file found by two items is counted once.

**Shortcuts Fixer**
- Finds shortcuts on the desktop, in the Start menu and in Quick Launch whose program or file no longer exists, in folders with names in any language.
- Shortcuts to network places, USB sticks and installer shortcuts are never reported. Removed shortcuts go to the Recycle Bin. Shortcuts that could not be checked are listed in the log.

**Uninstall Manager**
- Programs with their icon, publisher, install date, size, version and when they were last used, in lists: *All programs, Recently installed, Large programs, Rarely used, Windows apps (Store), Windows updates* and *System components*. Programs installed in the last week are marked **New!**; a panel shows the details of the selected one.
- Sizes that programs do not report are measured from their folder.
- **Uninstall** runs the program's own uninstaller (several at once with *Batch uninstall*) and then looks for leftover folders and registry keys.
- **Force uninstall** removes a broken program whose uninstaller fails; **Remove entry** takes an already-gone program off the list.
- Folders go to the Recycle Bin and registry keys are saved as .reg files before they are deleted.

### Speed up

**Startup Manager**
- Programs that start at sign-in (Run keys and Startup folders), scheduled tasks that run at startup or sign-in, and services that start automatically, each with its program's icon.
- Programs switch on and off like in Task Manager, tasks like in Task Scheduler, and services remember their old start type, so everything can be undone. Microsoft's own entries are hidden unless you ask for them.

**Context Menu Manager**
- Right-click menu entries of files, folders, folder background and drives. Commands are hidden with `LegacyDisable`, shell extensions through Windows' "Blocked" list; nothing is deleted.

**Software Update**
- Newer versions of your installed programs through **winget**, installed quietly one by one or all at once.
- Select a program (or right-click it) to **ignore** it for good or **skip** one version; *Show ignored* and *Stop ignoring* bring them back.
- Microsoft programs (runtimes, Visual C++, .NET) are hidden by default; untick *Hide Microsoft* to see them.
- Failures are explained in plain words.

### Health and repair

**Windows Repair**
- Windows' own check and repair tools with their output and progress shown live: DISM CheckHealth, ScanHealth and RestoreHealth, SFC /scannow, CHKDSK /scan of the Windows drive, and the component store analysis and cleanup (without `/ResetBase`, so installed updates stay installed).
- Ticked items run one after the other; each result is explained.

**Drive Health**
- For every drive: Windows' health verdict, temperature, how much of an SSD's rated life is left, total data written, power-on time, and errors the drive could not correct (uncorrectable reads, reallocated, pending and unreadable sectors), with an explanation when a drive needs attention.
- Read from Windows' storage view, the NVMe health log and the SMART attributes of SATA drives. Nothing on the drives is changed.

### Files

**Disk Space Analyzer**
- Folder tree with sizes and percentages, the 200 largest files and space per file type, for a whole drive or any folder.

**Duplicate Files Finder**
- Searches the folders or whole drives you choose, with all their subfolders (the list is kept for next time).
- **Identical files** (default): exactly the same content — files are compared by size, then the first 64 KB, then SHA-256 of the whole file. In *Options* you can also match by name, size or modified time.
- **Similar pictures**: the same photo resized, saved with more compression, turned (with or without a rotation tag), made brighter or darker, or converted to another format (jpg, png, bmp, gif, tif), found by how the pictures look rather than their bytes (a perceptual hash finds candidates, then shape and colour are checked; every copy is compared with the best one), at three levels of closeness. A preview shows the selected picture and its resolution. Pictures are remembered, so searching the same folders again is fast.
- Options: skip small files, only chosen file types (pictures, music, videos, documents, archives, programs, or your own extensions), skip folders, search subfolders or not.
- After a search, the status line says how many files were compared and how many were skipped and why.
- *Select all* ticks every copy except the one to keep (the oldest identical copy, or the picture with the most pixels). Ticked copies go to the Recycle Bin.

Every list has **Select all / Select none** and can be sorted by clicking a column header. Nipsis writes to the disk
only when something changes, which keeps SSD wear to a minimum.

### Settings backup and debug log

Settings has **Export settings** and **Import settings**: one .json file with everything you set in Nipsis (language, theme, ticks, your own cleaner items, duplicate finder folders and options, ignored updates, hidden entries, the start types of services you turned off). Importing replaces the current settings and restarts Nipsis.

**Copy debug log** copies Nipsis's log (with its version and the Windows version) so it can be pasted into a bug report; **Open log folder** shows the file.

## Updates of Nipsis itself

At start Nipsis checks GitHub Releases for a newer version (this can be turned off in Settings). When there is one, the
update window opens with what's new, and an "Update to ..." button stays at the bottom left. Updating downloads the
small standalone zip (never the installer) into memory, checks its SHA-256 against the release, writes only the new
`Nipsis.exe` once (about 50 MB, to spare the SSD), puts it in place with a rename and restarts; the previous exe is kept as `Nipsis.old.exe` until the next start. This works the same for copies installed
with Setup and for the standalone exe. Every check is written to the log.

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
