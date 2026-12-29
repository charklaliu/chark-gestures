# Build and release

## Windows (x64)

Requires Windows with .NET Framework 4.8 and its Framework64 C# compiler; no Java, Node, or browser extension installation required.

```powershell
.\Package.cmd
.\scripts\test.ps1
```

Output: `dist/CharkGestures-<version>.exe`, `dist/CharkGestures-Windows-<version>.zip` and SHA256SUMS.txt after tests. The root executable and build output are not tracked.

The workflow in `.github/workflows/windows.yml` runs on Windows 2025, builds the same package, runs regressions, and uploads the output as a workflow artifact. On a `vX.Y.Z` tag matching the assembly version, it creates a **draft prerelease** for manual review. A maintainer must publish it after real browser acceptance.

The workflow does not need a personal access token; the release job uses the short-lived GITHUB_TOKEN and has contents:write only for draft creation. The build job is read-only. Do not put signing keys, translation credentials or user data in Git.

## Publication checklist

- The Windows source is licensed under MIT; keep the copyright and third-party notices.
- Decide whether to publish Windows alone initially or wait for macOS source review.
- Review third-party licenses and provenance of vendored Bouncy Castle binaries; retained MIT notice.
- Review the unified source and initialize a clean Git history. Do not commit previous personal-release directories, working logs or real user configs.
- Validate the GitHub runner build and perform manual physical right-drag and translation tests.
- Tag only after testing. Draft release remains unpublished until explicitly reviewed.
- The default GitHub repository is charklaliu/chark-gestures. The client expects a stable vX.Y.Z release with CharkGestures-X.Y.Z.exe and a matching .exe.sig file containing the Base64 Ed25519 signature of the actual executable. Sign externally using the authorized release key; never upload private keys. The workflow intentionally does not generate signatures without configured trustworthy signing. Domestic HTTPS endpoints can be configured locally without modifying source.
- Add released EXE and ZIP hashes; do not call unsigned binaries Authenticode signed.

## Cross-platform follow-up

Recommended layout when macOS source is reviewed: `windows/` and `macos/`, each with its own build workflow. macOS artifacts should be ZIP/DMG, conditional on the actual build system, signing and notarization requirements. A macOS app must retain its actual minimum OS version.
