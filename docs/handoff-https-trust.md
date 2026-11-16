# Handoff: HTTPS Certificate Trust

## Current checkpoint

- Branch: `dev`
- Local checkpoint commit: `ef89b2a chore: checkpoint HTTPS development workflow`
- The checkpoint is local only and has not been pushed.
- The code checkpoint was clean when committed. This handoff and the small deployment-doc correction are in a follow-up local commit.
- Docker PostgreSQL 18 container `deploy-postgres-1` is healthy. Preserve volume `deploy_postgres-data`; do not use `down -v`.
- API container is configured HTTPS-only on host port 5080 / container port 8443. PostgreSQL was not recreated.

## Implemented and checkpointed

- ASP.NET Core 10 solution, Npgsql PostgreSQL readiness check, and `/health/live` and `/health/ready` endpoints.
- HTTPS-only Kestrel/Docker configuration and removal of the HTTP launch profile.
- Unity startup scene and connection panel, defaulting to `https://localhost:5080/health/ready`.
- Linux GitHub Actions job for all branch pushes and pull requests, with PostgreSQL 18, an ephemeral TLS certificate, locked .NET restore/build, HTTPS health checks, and an HTTP rejection check. semantic-release remains main-only.
- Local certificate setup script `tools/setup-local-https.ps1` creates a private root CA, a localhost/LAN server certificate, PFX and public CER, and stores the PFX password in ignored `.env`.

## Blocking issue

The Windows current-user root store has not been shown to trust `.local-certs/local-root-ca.cer`. The script's `.NET X509Store.Add` did not persist the root. `certutil -user -addstore Root` printed success/already-present, but a subsequent .NET `X509Store` query still found no matching thumbprint. A regular `X509Chain.Build` for `localhost.pfx` therefore returned `PartialChain`; Windows TLS requests to the API failed. No certificate-validation bypass was added.

The original `dotnet dev-certs https --trust` path also proved inconsistent in this environment: it reported success, while `dotnet dev-certs https --check --trust` and the current-user Root store did not confirm trust. The dev-certs leaf certificate should not simply be imported as a root CA.

## Next task

Research the recognized Windows local-development CA trust workflow from authoritative Microsoft/.NET documentation, compare it with `dotnet dev-certs` and the custom local CA approach, then verify the least-privilege supported import path on this machine. Check the root thumbprint in `CurrentUser\Root` and build a normal `X509Chain` for the exported server PFX before restarting API. Keep TLS validation enabled.

After trust is verified:

1. Re-export the server PFX and public root CER from the active CA; verify subject, issuer, SAN, thumbprints, validity, and chain.
2. Recreate only the API service with HTTPS. Leave PostgreSQL and its volume untouched.
3. Verify `https://localhost:5080/health/live` and `/health/ready` with the normal Windows TLS trust chain; confirm plaintext HTTP cannot connect.
4. Open the Unity `Startup` scene in Play Mode and confirm the status panel reports both services ready.
5. Check the Linux workflow syntax and run the closest local equivalent if available. Do not claim GitHub Actions passed until it actually runs remotely.
6. Update certificate setup and LAN instructions to match the verified trust flow. Share only a public CA certificate with LAN clients; keep CA/server private keys local.

## Important paths

- `.github/workflows/quality-and-release.yml`
- `deploy/compose.yaml`, `deploy/Dockerfile`, `deploy/README.md`
- `tools/setup-local-https.ps1`
- `src/server/Api/Program.cs`
- `src/server/Infrastructure/Health/PostgreSqlHealthCheck.cs`
- `src/client/Assets/Scripts/Core/ConnectionStatusPanel.cs`
- `src/client/Assets/Scenes/Startup.unity`

`.env` and `.local-certs/` are Git-ignored. Never add their contents to the repository.
