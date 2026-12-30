# K-Win v1.6.0

## New

- **Large files** (Tools): find the biggest files and folders and move ticked files to the Recycle Bin. Windows, program and system files cannot be ticked.
- **Update from inside the app** (Settings > Updates > Update now): the download is checked against its published SHA-256 before K-Win replaces itself and restarts. From 1.5.0 or earlier, download this version manually.
- **New logo and icon.**

## Fixed

- A second running copy of K-Win no longer fails because the log file is in use.

## Download

`K-Win-1.6.0.exe`: portable, self-contained Windows x64. Nothing to install. 63.8 MB (66,848,198 bytes).

SHA-256: `F3A5778641CD5F492A74A599B225146844E89F8A2C6CFF98B41A9E49EBF2E711`

Verify it:

```powershell
Get-FileHash .\K-Win-1.6.0.exe -Algorithm SHA256
```

**The executable is unsigned.** Windows SmartScreen may show "Windows protected your PC": click **More info → Run anyway**.

## Important limitations

- **Requires Windows 11. Manual Windows 11 validation is pending.** Built and tested on Windows 10 (build 19045) with 177 automated tests and a read-only developer preview. Take a restore point before use.
- The in-app update has been tested with simulated downloads only, not yet against a real newer release.
- Removing large files and cleanup cannot be undone from K-Win.
