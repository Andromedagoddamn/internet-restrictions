# Project Instructions

## Language
- Keep all source code UI strings, scripts, documentation (`README.md`), screenshots, and GitHub release notes in **English only** (no Russian text).

## Local Builds (`builds/`)
- Save every compiled executable inside the `builds/` directory.
- Name builds sequentially: `InternetRestrictions1.exe`, `InternetRestrictions2.exe`, `InternetRestrictions3.exe`, etc.
- Build command:
  ```powershell
  C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /win32manifest:app.manifest /out:builds\InternetRestrictions<N>.exe InternetRestrictions.cs
  ```

## GitHub Releases
- Commit, push to `main`, and publish GitHub releases as changes are completed.
- Attach **only the single latest executable** to each GitHub release, named `InternetRestrictions.exe` (so `releases/latest/download/InternetRestrictions.exe` always points to the current build). Never upload multiple `.exe` versions or numbered duplicates to a release.

## Screenshots
- Keep `docs/screenshots/applications.png` and `docs/screenshots/blocked.png` up to date whenever the UI changes.
- Use sample process rows (`explorer`, `notepad`, `mspaint`) when generating screenshots so personal paths are not exposed.
