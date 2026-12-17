# Changelog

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
