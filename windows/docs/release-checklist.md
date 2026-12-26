# Windows release checklist

## 1. Build and package

```powershell
cd windows
.\scripts\package-release.ps1
```

The script runs the Release build and tests, publishes a self-contained
`win-x64` executable, creates the portable archive and the NSIS installer, and
writes checksums. The outputs are:

- `dist\SSHeer-1.0.0-win-x64-portable.zip`
- `dist\SSHeer-1.0.0-win-x64-setup.exe`
- `dist\SHA256SUMS.txt`

The NSIS script is `installer\SSHeer.nsi`; its license page uses
`installer\LICENSE.txt`, which must stay UTF-8 with BOM. The release build
downloads NSIS 3.10 into `windows\.tools\` if it is not already available.

## 2. Verify

- 42 automated tests pass during the build.
- Install silently to a temporary directory, check files, Start Menu/Desktop
  shortcuts and HKCU uninstall entries, then uninstall and check cleanup.
- Start the portable build after extracting the ZIP and confirm the app opens.
- Check the installer pages: welcome, bilingual license, components, directory,
  install, finish, and the Russian/English language selection.
- Check that `SHA256SUMS.txt` matches the two archives.
- Run the app in light/dark and Russian/English, including the SSH guide, before
  publishing.

## 3. Commit and tag

The existing `v1.0.0` tag belongs to the macOS release; use a separate tag for
Windows.

```powershell
git add .
git commit -m "Add SSHeer for Windows 1.0.0"
git tag -a windows-v1.0.0 -m "SSHeer for Windows 1.0.0"
git push origin main --follow-tags
```

Then create a GitHub release from the `windows-v1.0.0` tag with the title
**SSHeer for Windows 1.0.0**, paste [`RELEASE_NOTES.md`](../RELEASE_NOTES.md)
as the description, and attach the three files from `windows\dist\` listed
above.

If the GitHub CLI is installed, the attachment step can be:

```powershell
gh release create windows-v1.0.0 `
  "dist\SSHeer-1.0.0-win-x64-portable.zip" `
  "dist\SSHeer-1.0.0-win-x64-setup.exe" `
  "dist\SHA256SUMS.txt" `
  --title "SSHeer for Windows 1.0.0" `
  --notes-file RELEASE_NOTES.md
```

## 4. Post-release

- Download both assets from the GitHub release once and verify their SHA-256.
- Make sure the README download links point to the published release.
- Never commit `dist/`, `windows/.tools/`, user profiles or proxy backups;
  they are ignored by `.gitignore`.
