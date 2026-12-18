---
title: "Installing Toucan"
status: active
updated: 2026-12-18
summary: "Install, upgrade and uninstall Toucan on Windows, macOS and Linux; what stays when you upgrade or remove it; SmartScreen, Gatekeeper and the Linux Secret Service."
---
# Installing Toucan

Choose your operating system on the [Toucan download page](https://toucan.rasyid.dev/#download), or browse [GitHub Releases](https://github.com/rasyidf/Toucan/releases). Each release lists `SHA256SUMS.txt`. Compare the downloaded file’s SHA-256 hash against its entry: use `shasum -a 256 <filename>` on macOS or Linux, or `Get-FileHash <filename> -Algorithm SHA256` in Windows PowerShell.

**Release candidates may not have every package below.** The download page lists the packages published for the selected release. RC2 has the Windows x64 installer and ZIP, both macOS DMGs, and Linux x64 and ARM64 tarballs, DEB and RPM packages. RC1 offered fewer packages.

## Windows

- **Installer** (`ToucanSetup-<version>.exe`): installs for the current user without administrator rights, adds a Start menu entry, and optionally a desktop icon, the `.tproj` file association and an *Open with Toucan* folder entry.
- **Portable** (`Toucan-<version>-portable-x64.zip`): unzip anywhere and run `Toucan.exe`.

Toucan 1.0 is not code-signed on Windows ([why](known-bugs.md#rel-02)), so SmartScreen may say *Windows protected your PC* the first time. Choose **More info → Run anyway**. This is asked once per version.

**Upgrade:** run the new installer; it replaces the old version in place. **Uninstall:** Settings → Apps → Toucan → Uninstall.

## macOS

Open the `.dmg` for your Mac and drag Toucan to Applications. Open Apple menu → About This Mac to check whether you have an Apple chip (`osx-arm64`) or an Intel processor (`osx-x64`). Toucan 1.0 is not notarized by Apple ([why](known-bugs.md#rel-02)), so the first time macOS says it cannot verify the app. Open it once, then use **System Settings → Privacy & Security → Open Anyway**. macOS asks again only after an update you install by hand.

**Upgrade:** replace the app in Applications. **Uninstall:** move Toucan to the Bin.

## Linux

| Package | For | Install |
|---|---|---|
| `toucan_<version>_amd64.deb`, `_arm64.deb` | Debian, Ubuntu and derivatives | `sudo apt install ./toucan_<version>_amd64.deb` |
| `toucan-<version>-1.x86_64.rpm`, `.aarch64.rpm` | Fedora, openSUSE, RHEL and derivatives | Fedora/RHEL: `sudo dnf install ./toucan-<version>-1.x86_64.rpm`; openSUSE: `sudo zypper install ./toucan-<version>-1.x86_64.rpm` |
| `Toucan-<version>-linux-x64.tar.gz`, `-linux-arm64.tar.gz` | any distribution | unpack, run `./Toucan` |

For RC builds, GitHub may replace the tilde in RPM filenames with a period. Use the actual downloaded filename when installing; compare its hash to the matching entry in `SHA256SUMS.txt`.

The packages install the app in `/opt/toucan`, a `toucan` command, a desktop entry and the `.tproj` file type. They need the ICU and fontconfig libraries, which most desktops have.

**Saved sign-in tokens and the Secret Service.** Toucan keeps the key that encrypts saved API keys and tokens in the Secret Service (GNOME Keyring or KWallet) through `secret-tool`. The packages recommend it; install it yourself if your system skipped recommendations: `sudo apt install libsecret-tools` (Debian, Ubuntu) or `sudo dnf install libsecret` (Fedora). Without a Secret Service, Toucan keeps the key in a file in your Toucan folder, readable only by you. A locked keyring makes saved secrets read as missing until you unlock it; Toucan never creates a second key. Set `TOUCAN_SECRET_KEY_STORE=file` to keep the key in the file deliberately.

**Upgrade:** install the newer package the same way. **Uninstall:** `sudo apt remove toucan` or `sudo dnf remove toucan`; for the tarball, delete the folder.

## What stays when you upgrade or uninstall

Uninstalling removes the program only. These stay, so a later install picks them up:

| What | Where |
|---|---|
| Settings, recent projects, logs (`logs/`), the version history and the translation memory | `Documents/Toucan/` |
| Accounts, saved API keys and tokens, the secret key file | `%APPDATA%\Toucan` (Windows), `~/.config/Toucan` (macOS, Linux) |
| The key that encrypts saved secrets | Windows: DPAPI; macOS: login Keychain; Linux: Secret Service (or the key file above) |
| Your projects | wherever they are; Toucan's per-project data is in each project's `.toucan` folder |

Delete those folders by hand to remove everything. Opening a project in an older Toucan is covered in [compatibility](compatibility.md).

## Updates

RC2 checks for updates at startup and only notifies you by default. In **Settings → About**, choose **Check for updates**, then **Download and install** for a single update. Enable **Automatically download and install updates** to download at startup. Toucan verifies the signed checksum list and package before queuing installation. You can cancel a download and retry from the beginning. Once it is ready, choose **Restart and install** to reopen the current project, or quit normally to install and stay closed. Cancelling the close prompt leaves the download ready. Close other copies of Toucan first.

Keep portable and tarball builds in a dedicated folder. Toucan checks the replacement before and after moving it into place. The previous copy stays in a neighboring folder named like `Toucan.update-XXXXXXXX/previous` until the new app starts successfully. On macOS the folder name starts with `Toucan.app.update-`. If power fails between moves and the app is missing, quit all copies and move `previous` back to the original location under its original name. Keep both copies if you are unsure which one is intact. Windows setup has no rollback copy. If setup fails, download the installer from the release page and run it again.

The Windows per-user installer, portable ZIP, macOS app and Linux tarball support this flow in writable locations. For package-manager and development builds, use **View release** and update manually.

Settings → About sets the channel (Stable or Preview) and turns the check off. Release candidates are published as pre-releases. From 1.0.0-rc.2, a release candidate checks the Preview channel until you choose a channel in Settings → About, so it hears about the next candidate; choosing Stable there means only final releases. 1.0.0-rc.1 on the Stable channel is told only about 1.0.0, so update it to rc.2 by hand.
