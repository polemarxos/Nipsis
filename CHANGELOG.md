# Changelog

## 1.12.0

- Similar pictures is much more accurate. Pictures are now compared in two steps: a perceptual hash (DCT) finds candidates, then a detailed check compares 16×16 thumbnails by shape (correlation, so brighter or darker copies still match) and colour. Copies turned 90°/180°/270° without a rotation tag are found too, and every picture in a group is compared with the group's best copy, so a group can no longer collect pictures that only look alike step by step. On a test set, "close" found 508 of 511 copies (the old method 434) with no wrong match among different photos, similar faces, two views of the same scene and screenshots of the same app.
- New "Similar pictures test" workflow: makes test photos and copies on Windows and lets Nipsis group them with Windows' own picture reading. Result: every copy found at all three levels (incl. copies with an EXIF rotation tag), no wrong group.
- The first similar-pictures search after updating reads every picture again (the fingerprints changed); later searches are fast again.

## 1.11.2

- Updates write about a third of what they did: the download is kept in memory and checked there, only Nipsis.exe is written (once, next to the running exe, and checked against the release), and putting it in place is a rename. Before, the zip, the extracted exe and a copy of it were all written (about 150 MB per update; the installer-based updates before 1.11.0 wrote even more).

## 1.11.1

- The log now records how much Nipsis writes to disk: at each start, for every job that wrote 5 MB or more (with the tool and the job), and in total when Nipsis closes. This shows which tool caused heavy writing.

## 1.11.0

- Updates no longer download and run the installer. Every copy, installed with Setup or not, downloads the small standalone zip, checks its SHA-256 against the release and replaces Nipsis.exe in place (the previous exe is kept as Nipsis.old.exe until the next start), then restarts. Windows' "Installed apps" shows the new version.
- New "Update test" workflow: builds the current code as an old version, installs it like Setup, lets it update itself from the newest release and checks that the new exe runs and matches the release's checksum.

## 1.10.0

- Duplicate Files: new "Similar pictures" mode in Options. It finds the same photo even when a copy was resized, saved with more compression, rotated by the camera or converted (jpg, png, bmp, gif, tif), by comparing how the pictures look instead of their bytes. Three levels: very close, close (recommended), loose. The best copy (most pixels, then the biggest file) stays unticked, the size column shows each picture's resolution, and a preview on the right shows the selected picture. Fingerprints are remembered, so a second search of the same folders is fast.

## 1.9.2

- Duplicate Files: after a search the status line says how many files were compared and how many were skipped (smaller than the size limit, other file types, unreadable), so an empty result can be understood. Each search is written to the log with its options.
- Shortcuts Fixer: a shortcut to a folder that is also shared on the network was treated as a network shortcut and never reported when its target was gone.

## 1.9.1

- Startup Manager: more icons load. Helpers without an icon of their own (Update.exe, update checkers, service .exe files) now show the icon of the program's main .exe next to them, or Windows' standard icon for the file. Icons that could not be read at the exact size are read at 32 px and scaled. Entries that still have no icon are written to the log.

## 1.9.0

- Startup Manager: every program, task and service shows its program's icon (tasks and services without one get a clock or gear).
- Uninstall Manager: narrower columns, so Version and Last used fit without a sideways scroll bar.
- New screenshots in the README.

## 1.8.1

- The update check at start now opens the update window when a newer version exists. Before, it only showed a small "Update to ..." button at the bottom of the sidebar, easy to miss. Every check (and why one was skipped) is written to the log.

## 1.8.0

- Uninstall Manager redesigned: program icons; lists on the left (All programs, Recently installed, Large programs, Rarely used, Windows apps, Windows updates, System components) with counts; a "New!" mark for programs installed in the last 7 days; Last used column (from Windows' Prefetch); sizes measured from the install folder when a program does not report one; a details panel with a big "Uninstall this program" button; Batch uninstall with ticks; Force uninstall for broken programs; Remove entry for programs that are already gone. Store apps are removed with Remove-AppxPackage and Windows updates with wusa.
- Uninstall Manager: leftover folders inside Program Files were never offered (they were treated as protected); now only Program Files itself, drives, Windows and the profile folders are left alone.
- Shortcuts Fixer: shortcuts that keep their target only in their item list (no LinkInfo), like some uninstaller shortcuts, are now checked. Shortcuts that could not be checked are written to the log.
- Software Update: "Never update" is now "Ignore program", with a right-click menu, tooltips and a Status column (Ignored / This version skipped). Microsoft programs are hidden by default ("Hide Microsoft" shows them) and left out of Update all.
- Settings: Copy debug log and Open log folder. The settings page scrolls in small windows.

## 1.7.0

- Disk Cleaner: after Analyze, "Show files" (or a double-click on an item) lists every file it would delete: name, size, date and folder, biggest first, with search, Open folder and Save list (.txt or .csv). Untick files to keep them this time.
- Duplicate Files options: "Search all subfolders too" (on by default); off searches only the files directly in the chosen folders.
- Lists: the readable group titles of 1.5.1 were not drawn because of a 64-bit structure layout mistake; fixed.

## 1.6.0

- Disk Cleaner: your own items can search a whole drive (e.g. `C:\` for `*.dmp`) or a system folder. Only file types you name are allowed there: every file, and program, system and personal types (exe, dll, sys, documents, pictures...) are refused, and folders are never removed.
- Settings: Export settings and Import settings, one backup file with everything you set in Nipsis. Importing restarts Nipsis.

## 1.5.2

- Drive Health: "Uncorrectable Error Count" (SMART 187) is counted in Errors again, as Samsung Magician shows it, with a note explaining it. 1.5.1 had wrongly left it out. ECC error rate (195) and cable errors (199) are not added.

## 1.5.1

- Drive Health: shows Life left instead of Life used. Errors now count only errors the drive could not correct and bad sectors (reallocated, pending, uncorrectable), like HWiNFO; corrected read errors made a healthy Samsung 870 EVO look faulty. Temperature of Samsung SATA SSDs (attribute 190). SMART is also read through the older SMART call when a controller refuses ATA pass-through.
- Windows Repair: the percentage is shown in the Result column and the status line while a check runs.
- The Add/Edit folder window and the Duplicate Files options window opened squeezed to a narrow strip; they now size themselves to their content (also on 125 %/150 % screens).
- Lists: dark scroll bars again (1.5.0 made them light), group titles drawn in a readable colour, and no sideways scroll bar when the columns fit.

## 1.5.0

- Disk Cleaner: your own folders and files can now be edited (Edit button or double-click). For each one: a name, which files to delete (e.g. `*.tmp|*.log`) and which to keep, this folder and its subfolders / only this folder / only the subfolders, only files older than N days, delete folders left empty, and move to the Recycle Bin instead of deleting. Items added with earlier versions keep working as before.
- Duplicate Files Finder: Options window to match by content, name, size and/or modified time, skip files smaller than a size, look only at chosen file types (or your own extensions), and skip folders. "Add drive" adds a whole drive. The folder list is kept for next time.
- Lists are easier to read in the dark theme: group titles in a light colour, and selected rows keep readable text.

## 1.4.0

- New: Windows Repair. Runs DISM CheckHealth, ScanHealth and RestoreHealth, SFC /scannow, CHKDSK /scan and the cleanup of old update files (with a size check first), one after the other, with the output shown live and each result explained in plain words.
- New: Drive Health. Health, temperature, SSD life used, total data written and read, power-on time and errors of every drive (NVMe health log and SATA SMART data).
- New: Uninstall Manager. Installed programs with size and install date, search, the program's own uninstaller, then a search for leftover folders (to the Recycle Bin) and registry keys (backed up as .reg first).
- Software Update: "Never update" and "Skip this version", and failed updates explained in plain words (e.g. "The new version installs in a different way than the one you have").
- Every list can be sorted by clicking a column header.
- README rewritten to describe what Nipsis does.

## 1.3.0

- File Shredder and File Encrypter were removed, so Nipsis stays focused on cleaning and care. Files encrypted with an earlier Nipsis (.nipsis) can be opened with Nipsis 1.2.0 from the releases page.

## 1.2.0

- Startup Manager now also shows scheduled tasks that run at startup or sign-in, and services that start automatically (or were disabled), grouped by kind. "Hide Microsoft entries" (on by default) hides the parts of Windows. Services are disabled with "sc config" and get their old start type back when enabled again; they cannot be deleted here.
- "Select all" and "Select none" buttons on every page with a list. In Duplicate Files, "Select all" ticks every copy except the oldest one of each group.
- File Shredder: choose the method: Quick (1 random pass, recommended), Zeros (1 pass), DoD 5220.22-M (3 passes), DoD 5220.22-M ECE (7 passes) or Gutmann (35 passes), each with a short explanation.
- Disk Cleaner: the total no longer counts a file twice when two items find it (memory dumps inside error reports were counted in both).
- Numbers follow the app's language (1,655 in English, 1.655 in Greek) instead of Windows' region.
- File Encrypter works on the selected files (or all files when none is selected), and says when the original files were kept.
- Startup Manager shows the real error when Windows refuses a change, instead of reporting success.

## 1.1.3

- File Shredder: a shortcut-like file link (symbolic link) is now only removed; before, its target file would have been overwritten too.
- File Shredder: Stop now waits for the current file to finish, so a file is never left half overwritten.
- File Encrypter: tells you when an original could not be shredded after encrypting (e.g. still open in another program).
- Buttons that were greyed out (nothing to clean, nothing ticked) stay greyed out after a job ends or fails.
- An unexpected error is shown once instead of in a long row of messages.
- Opening Nipsis while it is already open brings the open window to the front.
- Duplicate Files Finder fills long result lists much faster.
- Disk Space Analyzer no longer fails to open when a USB drive is removed at the wrong moment.

## 1.1.2

- Fixed: Disk Cleaner showed "Object reference not set to an instance of an object" at start and when ticking items. While Windows builds the list it reports each tick before all rows exist; Nipsis now only looks at the item that changed.

## 1.1.1

- Fixed: Nipsis 1.0.1 and 1.1.0 closed at start with "Object reference not set to an instance of an object". The lists tried to resize their last column before they had any columns.
- Unexpected errors now show where they happened and save the full details in %AppData%\Nipsis\app.log.

## 1.1.0

- Disk Cleaner: new items for memory dumps (*.dmp: blue screens, MEMORY.DMP, live kernel reports, program crash dumps), NVIDIA app update downloads (ota-artifacts), NuGet packages, the pip and uv caches, and program caches in .cache.
- For uv only its download cache is cleaned; the Python versions and tools uv installed stay.
- AI models in .cache (Hugging Face, PyTorch, Whisper) are kept by the .cache item and have their own item, not ticked by default.
- You can add your own folders and files to the Disk Cleaner (buttons or drag and drop). System and main personal folders are refused, and the cleaner asks before emptying them.

## 1.0.1

- Shortcuts Fixer: shortcuts into folders with Greek (or other non-English) names were wrongly shown as broken. The path stored in the shortcut is now read with Windows' own code page, and a shortcut is only reported when its target is surely missing.
- The lists no longer show a light strip at the right end of their header in the dark theme.

## 1.0.0

- First version of Nipsis, in Greek and English, with a light and a dark theme.
- Disk Cleaner: temporary files, Windows caches, error reports, crash dumps, Recycle Bin and browser caches.
- Shortcuts Fixer: finds and removes shortcuts whose target no longer exists.
- Startup Manager: enable, disable or delete startup programs (works like Task Manager).
- Context Menu Manager: turn right-click menu entries off and on again.
- Software Update: update installed programs with winget.
- File Shredder and File Encrypter (AES-256 with a password).
- Disk Space Analyzer and Duplicate Files Finder.
- Updates itself from GitHub Releases after checking the download's SHA-256.
- Tools Nipsis downloads are kept in a "tools" folder next to Nipsis.exe.
