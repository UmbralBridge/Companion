# Windows release signing

Run the following PowerShell commands from a reviewed checkout of the UmbralBridge Companion. The commands use .NET 10. Keep a trusted copy of the signer and the public key separate from future downloads. Never sign with a tool supplied by an unreviewed release.

## Compatibility

The manifest uses only [ML-DSA-87 (FIPS 204)](https://csrc.nist.gov/pubs/fips/204/final). The updater fails closed on systems without native ML-DSA support. Run the self-test on the signing host and on target Windows builds before distributing updates. The test uses an ephemeral key in memory and exercises encrypted PKCS#8 export, import and signature verification. .NET 10 marks the ML-DSA PKCS#8 APIs as experimental. Keep the tool and a tested backup before upgrading the SDK.

The CI command `check-key-format` only checks the decoded key length. The local `check-key` command imports the key with the native provider. Sigstore verifies build provenance before signing and uses its own cryptographic infrastructure.

## Initial trust

Choose a private directory outside any repository or cloud sync folder, preferably on encrypted removable storage. Adjust the drive and directory below. Use a strong unique passphrase. The tool reads it twice without echo and stores an encrypted PKCS#8 key (AES-256-CBC, PBKDF2-HMAC-SHA256 with 600,000 iterations). Only the Base64-encoded 2,592-byte raw public key goes into the checkout.

```powershell
dotnet build tools/ForkSigner -c Release
$tool = "tools/ForkSigner/bin/Release/net10.0/ForkSigner.dll"
$key = "E:\Signing\hass-agent.p8"
dotnet $tool self-test
dotnet $tool init $key
dotnet $tool check-key
```

Back up the encrypted key and keep the passphrase separately. Record the public key fingerprint independently. Commit only `src/UmbralBridge/Security/ForkPublicKey.txt` from initialization. An empty public key blocks both release builds in CI and automatic installation. Earlier installations without this key need an initial trusted installation.

Initialization reads the encrypted file back and verifies a random challenge before writing the public key. To test recovery, restore a separate copy outside the checkout and run the following command from the repository root. Enter the passphrase only at the interactive prompt. This check does not change either key or sign a release.

```powershell
dotnet $tool check-backup "E:\Signing\restored-hass-agent.p8"
```

## Publish

1. Review code, dependencies and workflow changes. Protect the release tags and require MFA. Set the project version, commit and create a matching tag such as `v1.0.0-beta.1` on the approved release commit. Use a fresh tag for each build. Keep main unchanged.
2. The tag workflow tests and builds the installer and archive. It signs both with Sigstore using GitHub OIDC and prepares a draft. Download the two files and both matching `.sigstore.json` bundles from that draft into a clean directory. Independently check the workflow run and exact commit before approving it.
3. Install a trusted [Cosign binary](https://docs.sigstore.dev/cosign/system_config/installation/) outside the checkout. Adjust the paths below. The signer verifies each bundle against the exact repository, tag, workflow and issuer. Review both hashes and the displayed tag. Enter `S` or `s` to continue to the local passphrase prompt. Any other response, including Enter alone, cancels signing with exit code 2.

```powershell
$tag = "v1.0.0-beta.1"
$assets = "C:\ReleaseReview\1.0.0-beta.1"
$cosign = "C:\Tools\cosign.exe"
dotnet $tool sign $key $tag $assets $cosign
dotnet $tool verify $tag $assets
```

4. If both commands succeeded, upload only `release-manifest.json` and `release-manifest.sig` alongside the four existing draft files. Download the draft into a fresh directory and repeat verification there. Publish only after that passes. Never upload the private key. The upstream Certum upload script is outside this fork's release process.

## Installation and recovery

The client requires a 4,627-byte ML-DSA-87 signature over the exact manifest bytes with the embedded public key. It checks the repository, tag, newer version, expiry, installer name, size, SHA-384 and embedded product identity. The standalone verifier also checks the archive. The client does not run Cosign. The maintainer checks Sigstore before signing. The private interface requires local confirmation before installation. It checks the downloaded file against the signed length and digest again while holding it open for reading through launch. This process does not provide an Authenticode publisher identity or SmartScreen reputation.

Manifests expire after 365 days. Publish a fresh signed release before expiry to keep upgrades available. Use a reliable system clock. For planned rotation, ship a transition build containing the next public key and approve it with the old key from a separate trusted signer checkout. Clients that miss the transition require a trusted manual upgrade. If the key is lost or compromised, stop publishing, disable automatic installation and distribute a replacement build and fingerprint through an independently trusted channel. There is no automatic revocation service.
