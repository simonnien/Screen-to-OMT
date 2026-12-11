# Third-party components

The standalone tool packages the official Electron 45.7.0 Windows x64 runtime (MIT; its LICENSE and Chromium third-party notices are included) and Open Media Transport 1.0.0.19 (its license is included). Original application code is under `LICENSE`.

Development-only dependencies include Electron's official download helper and `@electron/asar` 3.4.1 (MIT). Electron archives are downloaded through `@electron/get` with its checksum verification enabled; the packager uses Windows .NET ZIP extraction.

YouTube is played through Google's official IFrame Player API. Media is not downloaded or stripped of its video component. No FreeShow code or modified FreeShow installation is included in this standalone package.
