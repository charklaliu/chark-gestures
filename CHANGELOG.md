# Changelog

## 0.4.21 — GitHub publication preview

- Use the actual public GitHub repository, charklaliu/chark-gestures.
- Migrate the previous proposed update repository name without modifying domestic update or translation settings.

## 0.4.20 — Windows performance preview

- Reduce browser process lookup overhead and throttle selection accessibility probes, especially while idle or moving the pointer.
- Recover suspected timed-out mouse hooks only after pointer motion with no callbacks and all mouse buttons released.
- Optional remote mouse compatibility; ignore all CharkGestures replay events and lower-integrity injected events.
- Add tray listener status with aggregate counters; no URLs or selected text recorded.
- Preserve existing gesture, translation, and update-source configuration.

## 0.4.19 — Windows preview

- GitHub Releases is the default update source, with a configurable domestic HTTPS update channel.
- Update configuration is persisted independently with Windows DPAPI; existing gesture and translation settings are unchanged.
- Signed GitHub executables use allowlisted download redirects and the existing verified update/rollback path. Unsigned releases open the release page for manual review only.
- Unified source, bilingual README and GitHub Actions build/test/draft release workflow.

## 0.4.18 — Windows preview

- Restore the core gesture hook path; limit browser-menu detection to the relevant gesture path.
- Preserve custom translation settings during executable upgrades and keep an encrypted backup on save.
- Long-text translation card: scrolling, fixed copy controls, zoom in 10% steps, click-outside dismissal.
- Asynchronous clipboard copy and native browser context-menu recovery.
- Configurable JSON and raw POST translation service, response mapping and optional headers.

Automated regression coverage does not replace full physical mouse testing. This candidate should be labeled prerelease until real browser acceptance is complete.
