# War of Dawn account security deployment

The account API and updates use `https://1.13.193.56/`. IRC uses TLS on ports 7000 and 8088, validates the certificate for `1.13.193.56`, and authenticates through the account service. Plaintext IRC is bound to loopback for the service bot. Public HTTP account requests are rejected; the internal verification endpoint is not published by nginx.

## Server files and credentials

The maintained server bundle is in `Scripts/Server`. Run its tests before installation:

```powershell
python -m unittest discover -s Scripts/Server -p "test_*.py" -v
```

Upload the bundle to a private directory and run `install.py` as root. It validates tests, an isolated Ergo configuration, and nginx before switching the services. Existing databases must already have the v3 columns used by the previous WoD deployment. Installation backs up the database and configuration in a root-only `/var/backups/wod-deploy-*` directory.

The application runs as `wod-api` with systemd filesystem restrictions. The database lives in `/var/lib/wod-api/accounts.db` with mode 0600. Root owns `/etc/wod-api/secrets.json` with mode 0600; systemd supplies it through `LoadCredential`. Never put this file in the repository or an update package.

The credential keys are `SMTP_USER`, `SMTP_PASS`, optional `SMTP_HOST`/`SMTP_PORT`, `CODE_KEY`, `BOT_TOKEN`, `INTERNAL_KEY`, and `IRC_OPER_PASSWORD`. The installer generates the internal keys on first use. Revoke an old SMTP authorization code in the mailbox provider as well as replacing the configuration value. Restart `wod-api` after editing credentials.

The initial security migration invalidates legacy sessions and verification codes. It also replaces administrator passwords that the old bootstrap wrote to the journal. Administrators recover access with the password-reset screen and their bound mailbox. Existing player password hashes remain usable and are upgraded on successful login; new passwords require 12–128 characters.

Passwords are derived with salted PBKDF2-SHA256. Session tokens are random and only their SHA-256 digests are stored. Verification codes are purpose-bound HMAC values with expiry and attempt limits. Email quotas use an independent event history instead of counting replaceable pending codes.

Logout revokes the current token. Device unbinding, password changes/resets, bans, and “revoke all” revoke every affected token. The service bot disconnects the account's active IRC connections; other non-revoked sessions may reconnect after ordinary logout. The bot has only the IRC `kill` privilege and never logs authentication payloads.

The HWID is a client-reported anti-abuse signal, not hardware attestation. Its presence and consistency are checked for every session operation. IRC additionally checks the source IP; refresh the session or log in again after changing networks. A modified client can manufacture a different fingerprint, so the one-account-per-device rule is not an unbreakable anti-cheat boundary.

Guest usage is charged by server time while a guest session remains active, including after an unclean client exit. Session sweeps enforce trial exhaustion and token expiry without trusting client heartbeat reports.

## TLS renewal

The publicly trusted IP certificate is issued by Let's Encrypt using its short-lived profile. It lasts approximately six days. `wod-certificates.timer` checks renewal every six hours using `/opt/wod-certbot/bin/certbot`; the distribution's older Certbot cannot renew IP certificates. TCP 80 must remain reachable for HTTP-01, and TCP 443 serves HTTPS.

The deploy hook copies the renewed certificate into `/etc/wod-tls` and reloads nginx and Ergo. The private key is readable only by root and the dedicated Ergo group. Renewal was exercised with `certbot renew --cert-name wod-ip --dry-run --run-deploy-hooks`.

Client TLS uses the normal system certificate chain, identity, and validity checks. The short-lived certificate does not rely on an online revocation endpoint. No trust-all callback or certificate-check bypass is used.

## Publishing signed updates

The first upgrade from a historical client requires a trusted manual bootstrap because old clients cannot validate the new signed SHA-256 metadata. Subsequent releases use the signed updater.

The publisher's RSA private key is protected by Windows DPAPI at `%USERPROFILE%\.codex\keys\wod-update-signing.dpapi`. Keep a secure recovery backup of the key and its Windows profile. It is not stored on the game server. The public key is embedded in `ClientUpdater/SignedUpdates.cs` and saved as `Scripts/Server/update-public-key.xml`. A key change requires a deliberate client update.

```powershell
Scripts\Build-WoD.bat deploy
Scripts\Publish-WoDUpdates.ps1 -ModPath '<installed mod>' -OutputPath '<new staging directory>' -IncludeMusic
```

The publisher uses an allowlist of client binaries, client configuration, translations, and optional music. It excludes player settings and logs. Each release has a signed `version` file, SHA-256 file identifiers, a monotonic release sequence, and an expiry. The sequence permits client-only security releases without changing the game version. Update instruction files have their own signatures; component downloads also verify the signed metadata.

Stage files on the server, verify signatures and hashes, and switch `version` last. Keep `master-list` independently writable by its existing updater. The game updater rejects HTTP, redirects, invalid signatures, expired metadata, rollback sequences, and paths outside the game directory.

## Verification

`test_accounts_api.py` covers authentication lockout, email cooldown/quotas, device validation, recovery-code reuse, hashed credential storage, session revocation, administrative authorization, and guest expiry. `SignedUpdatesTests.cs` covers authentic/tampered signatures, HTTPS requirements, path boundaries, release sequencing, rollback, and expiry.

`check_deployment.py`, run as root on the server, uses a temporary API account to verify HTTPS login, SASL over TLS, and actual IRC disconnection after logout. It sends no email and removes the temporary API account and tokens afterward. The externally managed nickname may remain reserved in Ergo.

The existing ImageSharp 2.1.13 dependency still produces NuGet vulnerability warnings. Replacing it across the legacy .NET Framework renderer and the .NET 8 renderers requires a separate compatibility migration; this security patch does not claim to resolve those dependency advisories.
