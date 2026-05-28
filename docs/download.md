---
title: Download & Install
description: Install the PolarH10 Windows research preview from the latest public release using the guided setup bootstrapper, or fall back to the offline installer bundle.
summary: The recommended path is the guided setup bootstrapper, which trusts the preview certificate when needed and installs the MSIX package directly.
nav_label: Download & Install
nav_group: Start Here
nav_order: 20
full_width: true
---

# Download & Install

Use this page when you want the packaged Windows app instead of building the repo from source.

<div class="caption-card">
  <span class="caption-card-title">Research Preview</span>
  <p>This installer is meant for research and developer use. It is self-signed, not backed by a public CA, so Windows still requires an admin-approved trust step the first time. The recommended setup helper performs that trust step when needed and then installs the MSIX package directly.</p>
</div>

<div class="action-row">
  <a class="button primary" href="https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10-Preview-Setup.exe">Guided setup (recommended)</a>
  <a class="button" href="https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10-offline-installer.zip">Offline installer bundle</a>
  <a class="button" href="ms-appinstaller:?source=https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10.appinstaller">Install with App Installer</a>
  <a class="button" href="https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10.cer">Download certificate</a>
  <a class="button" href="https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10.appinstaller">Download appinstaller</a>
  <a class="button" href="https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10.msix">Download MSIX</a>
  <a class="button" href="https://github.com/MesmerPrism/PolarH10/releases">Open releases</a>
</div>

## Fast path

<div class="step-grid logo-sequence">
  <div class="step-card">
    <div class="step-no">01</div>
    <h3>Run guided setup</h3>
    <p>Download <code>PolarH10-Preview-Setup.exe</code> from the latest release and open it like a normal installer helper.</p>
  </div>
  <div class="step-card">
    <div class="step-no">02</div>
    <h3>Accept the admin prompt if asked</h3>
    <p>Windows asks for elevation only when the preview certificate is not already trusted in <code>Local Machine &gt; Trusted People</code>.</p>
  </div>
  <div class="step-card">
    <div class="step-no">03</div>
    <h3>Let it trust the cert and install the MSIX</h3>
    <p>The helper downloads the latest <code>PolarH10.cer</code> and <code>PolarH10.msix</code>, verifies the certificate trust, and runs the direct MSIX install for the current Windows user.</p>
  </div>
  <div class="step-card">
    <div class="step-no">04</div>
    <h3>Launch PolarH10</h3>
    <p>When setup finishes, launch PolarH10 from the setup prompt or from the Windows Start menu.</p>
  </div>
</div>

The helper may still trigger Windows browser or SmartScreen friction because it is not backed by a publicly trusted code-signing certificate. It removes the need to browse certificate stores manually and does not depend on the App Installer metadata path.

## Manual fallback

Use this path if the guided setup helper is blocked by your environment or you need to install from already downloaded files.

### Offline bundle

1. Download [PolarH10-offline-installer.zip](https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10-offline-installer.zip).
2. Extract it.
3. Open PowerShell in the extracted folder.
4. Run:

```powershell
powershell -ExecutionPolicy Bypass -File .\Install-PolarH10.ps1 -Launch
```

The script trusts `PolarH10.cer` if needed, installs `PolarH10.msix` directly with `Add-AppxPackage`, and optionally launches the app.

### Manual certificate path

Before the first preview install on a machine:

1. Download [PolarH10.cer](https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10.cer).
2. Open the certificate file and choose `Install Certificate`.
3. Select `Local Machine`.
4. Choose `Place all certificates in the following store`.
5. Select `Trusted People`.
6. Finish the import, then install `PolarH10.msix`.

This import path requires local administrator rights on the machine.

Windows checks the machine certificate store when deciding whether the package is trusted. Until the project has a certificate from a publicly trusted CA, this step is required for the preview installer.

If App Installer reports a metadata or identity mismatch, use the guided setup helper or offline bundle. Both install `PolarH10.msix` directly and avoid the `.appinstaller` route.

If the direct download links return `404`, there is no public preview release yet. Use the source-build path in [Getting Started on Windows](getting-started.md) until the first preview release is published.

## Common install problems

<div class="card-grid logo-sequence">
  <a class="path-card" href="https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10-Preview-Setup.exe">
    <h3>Use the guided helper first</h3>
    <p>If you have been using the manual cert path, try <code>PolarH10-Preview-Setup.exe</code> first. It exists specifically to remove certificate-store browsing and App Installer metadata friction.</p>
  </a>
  <a class="path-card" href="https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10.cer">
    <h3>Windows still says the package is untrusted</h3>
    <p>Re-import <code>PolarH10.cer</code> into <code>Local Machine &gt; Trusted People</code>. Importing into the current-user store is usually not enough for this flow.</p>
  </a>
  <a class="path-card" href="getting-started.md">
    <h3>No preview asset yet or the release link is missing</h3>
    <p>Use the source-build path from Getting Started on Windows until the next public preview package is published.</p>
  </a>
  <a class="path-card" href="https://github.com/MesmerPrism/PolarH10/releases/latest/download/PolarH10-offline-installer.zip">
    <h3>Network or App Installer blocked</h3>
    <p>Use the offline bundle. It contains <code>PolarH10.msix</code>, <code>PolarH10.cer</code>, and the PowerShell install script in one zip.</p>
  </a>
  <a class="path-card" href="troubleshooting.md">
    <h3>The app installed but Bluetooth or device discovery still fails</h3>
    <p>The package trust step only affects install. For BLE, adapter, and H10 scan issues, move straight to the main troubleshooting guide.</p>
  </a>
</div>

## Requirements

- Windows 10 version 19041 or later
- Bluetooth Low Energy (BLE) adapter
- Polar H10 chest strap

The packaged app keeps the Bluetooth package identity required for the Windows GATT path used by this repo. The preview certificate trust step is separate from the app itself and only affects whether Windows accepts the package as trusted.

## Default save location

Installed builds default new recordings to:

```text
Documents\PolarH10\Sessions
```

Repo-local developer builds still default to the repo `session\` folder.

## Update behavior

The release pipeline publishes `PolarH10-Preview-Setup.exe`, `PolarH10-offline-installer.zip`, `PolarH10.msix`, `PolarH10.appinstaller`, and `PolarH10.cer`. The guided helper and offline bundle install the MSIX directly. The App Installer file is still published for environments that prefer that channel and is configured to check for updates on launch.

## Source-build fallback

If you are validating the code, changing the app, or no preview release is available yet, use [Getting Started on Windows](getting-started.md) and run the repo build directly.
