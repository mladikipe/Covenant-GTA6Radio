# Standalone Covenant Radio

On Windows x64 with .NET Framework 4.8, PowerShell and a modern .NET SDK, run `./Build.ps1` here, then `./Test/Check.ps1`. Build produces CovenantRadio.exe and CovenantRadioSetup.exe. The test uses a disposable mock game folder. Use `./Test/Check.ps1 -Live` after publication to verify both public downloads.

The build copies the pinned Glass module from the sibling downloads directory and checks its SHA-256. When updating Glass, update the pinned digest in Build.ps1 and RadioInstaller.cs, update the bundled version checks and tests, and include corresponding source with license notices in downloads.

## Publishing

- For a desktop release, edit ReleaseNotes.txt and increase Version.txt (major.minor.patch). Push those changes together with your code to main. GitHub builds and tests the app, then publishes both files. The radio-v tag is derived from Version.txt.
- For a Glass-only release, update downloads/gta6-custom-radio.asi in the repository root, increase GlassVersion.txt, and edit ReleaseNotes.txt. Push without changing Version.txt. The glass-v release leaves the desktop download marked latest.
- Never reuse a version. Pushes without changes to either version file do not publish anything. If a workflow fails, fix the problem and run it manually from main for the unpublished version.
- Release assets must retain their names. GitHub's SHA-256 digests are checked against the received files. The installer is unsigned. Only trusted maintainers should have release or workflow write access.
