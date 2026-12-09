# Shiva Assist: steps to the first public release (0.2.0)

Short, ordered list. The technical detail behind each step is in `tools/installer/README.md` and
`sites/assist-site/docs/RELEASE-DISTRIBUTION.md`. Nothing here deploys by itself: every upload is done by
the owner, and the AI agent asks before any step that touches the live site.

**The idea in one sentence:** a customer downloads a small *signed* setup from assist.shivacomputers.nl; the
setup checks the signature and SHA-256 of the real installer before it installs anything. So the order is
always: **test → sign → package → upload files → publish the manifest last**.

| # | Step | Who | Cost | Status |
|---|---|---|---|---|
| 1 | Second-PC test (`docs/SECOND-PC-TEST.md`), all OK | Owner | Free | Open |
| 2 | Fix anything NOT OK from step 1, CI green | Agent | Free | After 1 |
| 3 | Rehearsal build: tag `shiva-assist-rehearsal-1` on `develop` | Agent or owner | Free (Actions minutes) | Ready |
| 4 | Code signing: Azure Artifact Signing, Organization Public Trust | Owner | ~ $9.99/month (Basic) | Decision |
| 5 | GitHub secrets/variables for signing | Owner | Free | After 4 |
| 6 | Release PR `develop` → `main` | Owner approves and merges | Free | After 1-2 |
| 7 | Signed build: Actions → **shiva-assist · Release**, Rehearsal unticked | Owner | Free | After 5-6 |
| 8 | Upload to STRATO: files first, `releases.json` last, then the site's `data/releases.json` | Owner | Free | After 7 |
| 9 | Clean-PC download test (SmartScreen shows "Shiva Computers") | Owner | Free | After 8 |

## Step 3: rehearsal (practise without signing)

```bash
git checkout develop && git pull
git tag shiva-assist-rehearsal-1
git push origin shiva-assist-rehearsal-1
```

GitHub → Actions → **shiva-assist · Release** runs by itself. Download the artifact
`website-upload-0.2.0-REHEARSAL` and check the layout (`public/downloads/shiva-assist/…` plus
`data-releases-entry.json`). These files are unsigned: **never** put them on the live site.

## Step 4: code signing (owner decision)

Without a signature, Windows SmartScreen shows "Unknown publisher" and many customers will stop there, and
our setup refuses unsigned files on purpose. Options:

- **Azure Artifact Signing (recommended)**: about $9.99/month (Basic), needs a Pay-As-You-Go Azure
  subscription and *Organization* identity validation with a recent KVK extract. Microsoft does not clearly
  document whether a Dutch eenmanszaak is accepted: apply once and see. The release workflow is built for it.
- **Fallback: cloud OV certificate** (e.g. SSL.com eSigner, Sectigo OV): usually a few hundred euros per year and
  needs code changes in the setup and the workflow (see `tools/installer/README.md`, step 1).

## Step 8: upload order on STRATO (SFTP, document root `public/`)

1. Upload every file in `public/downloads/shiva-assist/` **except** `releases.json`.
2. Upload `releases.json` **last**: from that moment the setup offers the new version.
3. Add `data-releases-entry.json` to `data/releases.json` of `sites/assist-site` (PR into `develop`), run its
   tests, and upload `data/releases.json`. The download page then shows the button.

Rollback: put back the previous `releases.json` (and `data/releases.json`). Never overwrite or delete a
versioned file that was already published.

## Known limitations for 0.2.0 (accepted for the first release, fix later)

- The whole app runs as administrator (UAC at start, owner's choice for non-technical customers). The planned
  split into an unprivileged window plus a trusted elevated helper is in `docs/PRIVILEGED-REPAIR-SECURITY.md`.
- Undo records "Inconclusive" because there is no re-check after an undo; the app now says "scan again to confirm".
- ARM64 is built and packaged but has not been run on real ARM64 hardware.
