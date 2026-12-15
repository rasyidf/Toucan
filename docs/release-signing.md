---
title: "Release signing"
status: active
updated: 2026-12-14
summary: "Toucan 1.0 is not code-signed on Windows or macOS until funded (REL-02). What to supply when it is: the macOS Developer ID and notary key as GitHub secrets, and options for Windows."
---
# Release signing

**Status:** Toucan 1.0 ships without code signing on both Windows and macOS (decided 2026-12-12). Toucan is free and open source, and signing costs money every year and needs someone to own the accounts, so it waits for stable users and paid support or sponsorship. It is tracked as [REL-02](known-bugs.md#rel-02), outside the release candidates. This page is the setup for when that happens.

The release workflow (`.github/workflows/release.yml`) signs and notarizes the macOS app when the secrets below exist, and builds ad-hoc signed packages when they do not. A final release without them is allowed and ships ad-hoc signed (RC2-22); the run summary says which.

## macOS: what to supply

1. **Apple Developer Program membership** (USD 99 per year), for the account that will publish Toucan.
2. **A Developer ID Application certificate.** In Xcode → Settings → Accounts → Manage Certificates, add a *Developer ID Application* certificate, then export it from Keychain Access with its private key as a `.p12` file protected by a password.
3. **An App Store Connect API key** for notarization: App Store Connect → Users and Access → Integrations → App Store Connect API → generate a key with *Developer* access. Download the `.p8` file (it can be downloaded once) and note its Key ID and the Issuer ID.

Store them as repository secrets (GitHub → Settings → Secrets and variables → Actions), for example with the GitHub CLI:

```bash
base64 -i DeveloperID.p12 | gh secret set MACOS_CERTIFICATE_P12
```

```bash
gh secret set MACOS_CERTIFICATE_PASSWORD
```

```bash
gh secret set MACOS_SIGN_IDENTITY --body "Developer ID Application: Your Name (TEAMID1234)"
```

```bash
base64 -i AuthKey_ABC123.p8 | gh secret set APPLE_API_KEY_P8
```

```bash
gh secret set APPLE_API_KEY_ID --body ABC123
```

```bash
gh secret set APPLE_API_ISSUER --body 00000000-0000-0000-0000-000000000000
```

The workflow imports the certificate into a throwaway keychain, stores the API key as a `notarytool` profile, runs `packaging/build-macos-app.sh` with `SIGN_IDENTITY` and `NOTARY_PROFILE`, checks the result with `spctl --assess` and `stapler validate`, and deletes the keychain. Nothing is written to the repository.

A local signed build works the same way: `SIGN_IDENTITY="Developer ID Application: …" NOTARY_PROFILE=<profile> bash packaging/build-macos-app.sh build/macos`, after `xcrun notarytool store-credentials <profile> --key … --key-id … --issuer …`.

## Windows

Toucan 1.0 ships unsigned: the installer and the portable ZIP. Windows SmartScreen asks once before the first start; [install.md](install.md) shows the steps. When funded, signing goes into the `package-windows` job without changing the packages. The options are a cloud signing service, a code-signing certificate, or a free signing programme for open-source projects, if Toucan qualifies. Check the programmes first.

The update checksum signature is separate from code signing and already set up: see [Update signing key](#update-signing-key).

## Linux

Packages are not signed. Their SHA-256 checksums are in `SHA256SUMS.txt` on each release.

## Update signing key

Toucan's updater accepts a package only when `SHA256SUMS.txt` is signed with this key. It is Toucan's own key, costs nothing, and ships in rc.2 ([auto-update](specs/auto-update/design.md#release-side)).

| Part | Where |
|---|---|
| Private key (ECDSA P-256) | The `UPDATE_SIGNING_KEY` repository secret, and an offline copy held by the maintainer (confirmed 2026-12-14) |
| Public key | `Toucan.Core/Updates/update-public.pem`, built into the app |
| Check that they match | `update-signing-check.yml`, on each push to the rc.2 branch, and the release workflow itself |

Language packs (1.1) get a key of their own, which does not exist yet ([decisions](specs/language-packs/requirements.md#decisions)). A leak of one key then does not affect the other.
