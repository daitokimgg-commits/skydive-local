<div align="center">
  <h1>Sky · Skydive Local</h1>
  <p><strong>Make your desktop feel like your own.</strong></p>
  <p>Liquid Glass · Dynamic Island · Sky Link &nbsp;|&nbsp; Windows 10/11 x64</p>
  <p><a href="README.md">Русский README</a> · <a href="https://github.com/daitokimgg-commits/skydive-local">Official repository</a> · <a href="CONTRIBUTING.md">Contributing</a> · <a href="SECURITY.md">Security</a></p>
  <h3><a href="https://github.com/daitokimgg-commits/skydive-local/releases">↓ Downloads pending · Releases</a></h3>
  <p><sub>Version 3.5.10 has been prepared. No public installers yet.</sub></p>
  <img src="docs/assets/sky-dock.png" width="100%" alt="Sky interface preview: glass dock, Dynamic Island, and expanded menu">
  <p><sub>Interface preview — Dynamic Island, glass menu, and dock.</sub></p>
</div>

**Sky** is a desktop assistant for Windows, combining a glass dock, app controls, local voice commands and browser integration via Sky Link.

## Quick install (after release publication)

1. Open [Releases](https://github.com/daitokimgg-commits/skydive-local/releases) and select the official published version.
2. Download `Sky Offline.msi` or `Skydive Setup.exe`, once available. Check the SHA-256 against the release manifest.
3. Install and launch Sky from Start. Choose whether to replace the taskbar and enable Sky Link in Settings.

Releases is currently empty. The local 3.5.10 build is not ready for public downloads pending verification of third-party distribution rights and notices, privacy review and, if required, rebuilding. The local build manifest marks the installers as unsigned. [Full installation and verification instructions](#install-after-release-publication).

## Features

- A glass dock with optional Windows taskbar replacement, grouped windows, app search, auto-hide and quick controls.
- Dynamic Island for the assistant, media, events and notifications.
- Orbit focus tools: 5/15/25/45-minute presets, a locally saved note and a temporary shelf of up to four local file references.
- Sky Link, an opt-in Manifest V3 extension for Chrome and Edge: article search, selected text, media controls, navigation, and draft input.
- Local speech and intent models; optional Ollama/Qwen for some dialogue and page text tasks.
- Workspace folders, per-app audio and device information, subject to permissions and available drivers.

### Orbit

<div align="center">
  <img src="docs/assets/sky-orbit.png" width="92%" alt="Orbit preview: focus timer, local note and file reference shelf">
  <p><sub>Orbit above the dock: a 25-minute timer, a demonstration note and a temporary file reference shelf.</sub></p>
</div>

### Sky Link

<div align="center">
  <img src="docs/assets/skylink-panel.png" width="42%" alt="Sky Link side panel preview" />
  <img src="docs/assets/skylink-popup.png" width="42%" alt="Sky Link site permission menu preview" />
  <p><sub>Side panel and permission menu on the catalog.example demonstration page, not a real user account.</sub></p>
</div>

## Requirements

Windows 10 build 19041+ or Windows 11, x64. The Sky Link manifest specifies Chrome 116+; Edge uses the Chromium extension loading flow. Some features require WebView2, optional local models or installed desktop Office applications. Compatibility is not guaranteed across every PC configuration.

## Install (after release publication)

1. Open [Releases](https://github.com/daitokimgg-commits/skydive-local/releases) and choose a published version. No release is listed at the time of writing; do not download unverified copies.
2. For 3.5.10 the locally prepared installers are `Sky Offline.msi` (offline) and `Skydive Setup.exe` (interactive).
3. Verify the SHA-256 against the published manifest. The checksums of the locally prepared files are listed in the [Russian README](README.md#контрольные-суммы-локальной-сборки-3510).
4. Read the installer options, install, then launch Skydive Local. Taskbar replacement and extra connections are configurable. Extra components may require internet access and disk space.

Do not bypass Windows security; the prepared installers are unsigned. A checksum does not replace a digital signature.

## Sky Link (Chrome and Edge)

1. Enable Sky Link in Sky's settings and open its extension folder, or extract the corresponding `Sky Link.zip` from Releases.
2. Open `chrome://extensions` in Chrome or `edge://extensions` in Edge.
3. Enable Developer Mode and use **Load unpacked**. Select the directory containing `manifest.json`.
4. Pin the extension. Open an HTTPS site and use Sky Link's menu to grant access to the relevant features. Reload the extension after an update.

Sky Link requests optional site access. Depending on the user's permission, it can read ordinary article content, selected text, available page elements, video information and explicitly permitted tabs; it can also navigate and prepare field drafts. Permission can be temporary or remembered for a site, and revoked in its menu. Incognito access is not available. Site access is not a blanket authorization to submit forms. Authorized text fragments may be passed to a local Ollama model.

## Build and contribute

Windows, C# / WPF, .NET SDK 8.0.426:

```powershell
dotnet restore .\Skydive\Skydive.csproj --locked-mode
dotnet build .\Skydive\Skydive.csproj -c Release --no-restore
```

The [Russian README](README.md#сборка-из-исходников) explains publishing and packaging. Installer builds require verified external models and dependencies, Inno Setup 6, WiX 4.0.6, Python and the expected WebView2 bootstrapper. Do not commit generated installers, model caches, logs, user data or credentials. Public CI must use isolated tests and fixtures, not real browser accounts or installations.

## FAQ and support

- **Is it an OS?** No, Sky runs on Windows; the taskbar replacement is optional.
- **Can it run offline?** Core local speech features can; online features and optional component downloads require a connection.
- **How do I fix Sky Link?** Check that local Sky is running, both versions match, site access is enabled and the extension has been reloaded.
- **Why is battery data missing?** Windows can only report data supplied by a compatible device or driver.

The detailed guide remains in the local working copy (`installer/guide.txt`) and requires anonymization review before distribution. Open a bug report in **Issues** with your Windows version/build, Sky version, steps, and expected versus actual behavior. Never include unreviewed diagnostic logs, secrets or private information. For vulnerabilities, please follow [SECURITY.md](SECURITY.md).

## License

The project's first-party code is licensed under the [MIT License](LICENSE). Third-party dependencies and assets can have separate licenses and attribution requirements; see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md), [art credits](Skydive/Assets/ArtCredits.txt) and [intent model credits](Skydive/Assets/IntentCredits.txt). The MIT license for the project's own code does not override third-party terms; the binary release remains pending provenance, redistribution and notice review.