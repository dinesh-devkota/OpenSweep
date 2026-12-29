# Signing OpenSweep releases

Windows releases are built by GitHub Actions ([`.github/workflows/release.yml`](.github/workflows/release.yml)) and signed through [SignPath.io](https://about.signpath.io). Open-source projects can get this for free from the [SignPath Foundation](https://signpath.org). Until Windows signing is set up, the workflow still publishes unsigned Windows builds.

## Windows signing setup

1. **Apply for free OSS signing:** go to https://signpath.org/apply and fill in:
   - Project: OpenSweep, repository `https://github.com/dinesh-devkota/OpenSweep`, license MIT
   - Download page: `https://github.com/dinesh-devkota/OpenSweep/releases`
   - Turn on **2-factor authentication** on GitHub and SignPath; it's required.
2. **Once approved, in SignPath:**
   - Add the predefined **Trusted Build System "GitHub.com"** to your organization and link it to the project.
   - Create a **Project** with the slug of your choice.
   - Set its **Artifact configuration** to the contents of [`.signpath/artifact-configuration.xml`](.signpath/artifact-configuration.xml).
   - Create a **Signing policy** with the slug `release-signing` (Release certificate, manual approval).
   - Install the [SignPath GitHub App](https://github.com/apps/signpath) on this repository.
   - Create a **CI user**, add it as a *Submitter* on the signing policy, and copy its **API token**.
3. **In GitHub**, go to *Settings → Secrets and variables → Actions*:
   - Secret `SIGNPATH_API_TOKEN`: the API token from step 2.
   - Variable `SIGNPATH_ORGANIZATION_ID`: your SignPath organization ID (shown in SignPath under *Settings*).
   - Optional variables `SIGNPATH_PROJECT_SLUG` (defaults to the `OpenSweep` slug) and `SIGNPATH_SIGNING_POLICY_SLUG` (default `release-signing`).

## Releasing a new version

```powershell
git tag v1.0.1
git push origin v1.0.1
```

You can also run **Actions → Build, sign and release → Run workflow** from the default branch (`main`) and enter a version.

For Windows releases with SignPath enabled, the workflow performs these steps.

1. Builds `OpenSweep.exe` with that version and sends it to SignPath. Approve the request in SignPath; the workflow waits up to 1 hour.
2. Builds `OpenSweep-Setup.exe` around the signed exe (Inno Setup) and sends that to SignPath too, so there are **two requests to approve** per release.
3. Checks the signatures and publishes both files to the GitHub release. The direct links `releases/latest/download/OpenSweep-Setup.exe` and `releases/latest/download/OpenSweep.exe` then serve the signed files.

## In-app update requirements

The in-app updater requires a trusted Authenticode signature on both the running OpenSweep executable and the downloaded artifact. Sign the application and installer with the same signing key. A certificate renewal retaining that key is supported; a key change requires users to install the new trusted release manually. There is no unsigned-install override or automatic trust-on-first-use.

The current unsigned 1.2.0 release cannot establish this trust. Publish the first signed release and direct existing users to install it manually from the official release page. New-version checks and release notes remain available from unsigned source builds.

Each stable release must include `OpenSweep.exe` and/or `OpenSweep-Setup.exe` with GitHub's `sha256` asset digest. Keep the signed product name `OpenSweep` and file version aligned with the release's three-part version (revision zero). The updater rejects older, relabeled, wrong-product, unsigned, differently signed, or hash-mismatched files. Windows must also accept the signing chain and revocation checks at verification time.

## Android APK signing

The official Android release certificate has SHA-256 fingerprint `FC792F282BE754E0935E89C065C13B32B802667B8AB375CDFC07508AFD5D9F78`. To check a download, run `apksigner verify --print-certs OpenSweep.apk` and compare the signer certificate digest. Use the original OpenSweep Android keystore and alias for every OpenSweep release. This lets Android update both earlier OpenSweep releases and SqueakySift 1.4.0/1.5.0 installations.

For a new distribution, create a dedicated Android release keystore once, outside the repository. Keep an encrypted backup of the keystore and its passwords. Android requires the same application ID and signing certificate to install an update over an existing release.

```text
keytool -genkeypair -keystore opensweep-release.jks -storetype JKS -alias opensweep -keyalg RSA -keysize 3072 -validity 10000
```

From the directory containing the keystore, upload it directly to the repository’s Actions secrets with the GitHub CLI. This PowerShell command sends the encoded keystore to GitHub through standard input.

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes((Resolve-Path opensweep-release.jks))) | gh secret set ANDROID_KEYSTORE_BASE64 --repo dinesh-devkota/OpenSweep
```

In **Settings → Secrets and variables → Actions**, also set `ANDROID_KEY_ALIAS` to the alias you created, `ANDROID_KEYSTORE_PASSWORD` to the keystore password, and `ANDROID_KEY_PASSWORD` to the key password. On a version release the workflow signs and verifies `OpenSweep.apk` and adds it to the same GitHub release as the Windows downloads. An official combined release requires the Android signing secrets. Development APK builds use a separate debug key. Debug APKs from different workflow runs may have different test keys. Uninstall the old debug copy before installing a new one if Android reports a signature conflict.

## BLA release audit

Before signing, a separate read-only GitHub Actions job runs bla-agents 3.10.21 on copies of the unsigned Windows executable and every root classes*.dex file in the unsigned Android APK. Download BLA-release-audits from the release workflow to review the JSON reports. The job checks format recognition and matching SHA-256 hashes. Missing bytecode, a failed audit or a digest mismatch stops publication.

The audit job has no signing credentials and downloads the staged Windows executable and unsigned APK independently. It checks format recognition and SHA-256 consistency. Android uses R8 for release symbol renaming and optimization. Its DEX files are audited without modification.

Windows releases additionally stage a BLA 3.10.21 balanced .NET overlay after Obfuscar and before signing. The staging script checks the input and output digests, requires structural verification, and refuses to overwrite an existing staging output. The workflow then checks WPF startup on the staged executable. The BLA-windows-staging-report artifact records the sizes and hashes before signing. A failed stage or startup check stops the release.

The BLA .NET shield appends decoy data to the PE file. It does not encrypt or hide the original CLR metadata, and the overlay can be removed. Structural verification does not establish full runtime equivalence. BLA cannot prevent cloning this public MIT-licensed source repository. Android APKs receive R8 protection and BLA auditing only.

To reproduce locally with Python 3 and Node 24, run the following from a temporary output directory using paths to the script and artifacts.

    python /path/to/tools/bla-audit.py /path/to/OpenSweep.exe /path/to/app-release-unsigned.apk

## Release symbol renaming

Android release builds use R8 with optimization. Keep the Shizuku service and binder entry points stable. Windows release jobs use Obfuscar 2.2.48 to rename internal symbols while preserving public APIs, WPF pages, binding names and native interop. The pipeline loads the renamed application resources and main window before packaging. Both jobs check that application symbols changed before sending their outputs to the isolated BLA audit. Windows CI also exercises the Obfuscar and BLA staging steps without publishing. Signing consumes the protected build outputs. Mapping files stay on the build runners.

For local Windows reproduction run build.ps1 -NoInstaller, then tools/prepare-protected-windows.ps1 from the repository root with .NET Framework 4.8, the .NET SDK, Python and Node.js 24 installed. The script installs the pinned Obfuscar tool to a temporary directory, stages BLA output and checks WPF startup.

## Local BLA staging

On Windows with Python 3, Node.js 24, .NET Framework 4.8 and Obfuscar installed, build and rename the unsigned executable as described above. From the repository root, use fresh output paths.

```powershell
python tools/bla-protect-windows.py src/OpenSweep/obj/protected/OpenSweep.exe src/OpenSweep/obj/bla/OpenSweep.exe src/OpenSweep/obj/bla/report.json
powershell.exe -NoProfile -STA -File tools/check-protected.ps1 -BinaryPath src/OpenSweep/obj/bla/OpenSweep.exe
```

Only sign the staged executable after the startup check succeeds. Run the application smoke tests on Windows before distributing a release.
