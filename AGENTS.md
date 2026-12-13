# Development instructions

- Use GitHub as the source of truth. Work on a dedicated branch and review changes before merging into main.
- Preserve the exact game-assembly fingerprint check. Do not claim support for another game build without testing it.
- Build both projects on Windows with .NET Framework 4.8 and the supported locally installed game assemblies. Never commit proprietary game assemblies, local paths, credentials, personal data, bin/obj output or local Git metadata.
- Use a disposable single-player test save for runtime verification. Clearly disclose changes to Sandbox mode.
- Create releases with title and tag YYYYMMDD.HHMM using the current America/Detroit date and time at publication. Attach a verified executable and SHA256SUMS.txt when available; label untested releases as prereleases. Do not reuse old timestamps.
