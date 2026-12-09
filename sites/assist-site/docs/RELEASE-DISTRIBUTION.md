# Release distribution contracts

Shiva Assist uses three separate release contracts. They have similar names but different owners and different readers. Do not merge them, and do not change one without updating the others' consumers.

| Contract | Where it lives | Producer | Consumer | Owner repository |
|---|---|---|---|---|
| `shiva.assist.releases/1.0` (catalogue, plural) | `data/releases.json` on this site | Release publisher (hand-edited, reviewed) | `JsonReleaseRepository`, download page, update API | `shiva-assist-site` |
| `shiva.assist.release/1.0` (public API, singular) | `GET /api/v1/releases/latest?channel=stable\|preview` | `ApiController` from one catalogue entry | Desktop app update check | `shiva-assist-site` |
| `shiva.assist.release/1` (installer manifest) | Shipped with the MSI/bootstrapper build | Shiva Assist release pipeline | Installer and in-app verification | `shiva-assist` |

## Catalogue `shiva.assist.releases/1.0`

```json
{
  "schema": "shiva.assist.releases/1.0",
  "releases": [
    {
      "version": "1.0.0",
      "channel": "stable",
      "published": "2027-03-01",
      "minimumWindows": "10.0.19045",
      "architectures": ["x64", "arm64"],
      "downloadUrl": "https://assist.shivacomputers.nl/files/ShivaAssistSetup-1.0.0.exe",
      "sha256": "<64 lowercase hex characters>",
      "sizeBytes": 52428800,
      "notes": { "en": "First release.", "nl": "Eerste versie." }
    }
  ]
}
```

Rules enforced in code (`Release`, `JsonReleaseRepository`):

- The file is at most 1 MiB (checked before it is decoded) and is not empty. A valid empty `releases` list is the normal state before the first release.
- The top level is a JSON object; `schema` is exactly `shiva.assist.releases/1.0`; `releases` is a JSON array of objects.
- `version` is SemVer 2.0.0 without `+build` metadata (`1.2.3` or `1.2.3-preview.1`; no leading zeros, at most 64 characters) and appears **once** in the whole manifest. "Newest" follows SemVer precedence, not PHP's `version_compare()`.
- `channel` is `stable` or `preview`.
- `published` is a real calendar date in `YYYY-MM-DD` (`2027-02-30` is rejected).
- `downloadUrl` is exactly `https://host/path`: no user name or password, no port (not even an empty one), no query and no fragment, at most 2048 characters. The host is in `download_hosts` (`DOWNLOAD_HOSTS`), compared exactly in lower case; look-alike hosts are rejected. The path is canonical: segments of letters, digits and `.` `_` `~` `-` only, no percent-encoding, no empty segment and no `.` or `..` segment.
- An optional download path policy (`pathPrefixes`, each ending in `/`) can restrict the path to approved folders. It is off (`null`) until the owner approves the folders.
- `sha256` is 64 hex characters; it is stored in lower case.
- `sizeBytes` is a positive JSON integer.
- `architectures` is a non-empty list of `x64` and/or `arm64`, each at most once.
- `notes` maps two-letter language codes to non-empty text.
- Error messages never repeat values from the manifest, so a mistyped URL with credentials cannot end up in a log.

Rule enforced by the integrity tests (`tests/ReleaseManifestIntegrityTest.php`) for the shipped file:

- Every shipped release has English **and** Dutch notes (EN/NL parity).

One invalid entry makes the download page and the API fail loudly instead of offering a wrong file.

## Public API `shiva.assist.release/1.0`

The body is the catalogue entry plus `"schema": "shiva.assist.release/1.0"`, with fields in this order: `schema`, `version`, `channel`, `published`, `minimumWindows`, `architectures`, `downloadUrl`, `sha256`, `sizeBytes`, `notes` (always a JSON object, possibly empty). Errors use RFC 9457 problem documents. The API is read-only (`GET`, `HEAD`); it informs the client and never instructs it.

## Installer manifest `shiva.assist.release/1`

Owned by `ShivaComputers-nl/shiva-assist` and documented there. This site does not read or produce it.

## Before publishing a catalogue entry

A catalogue entry is a public promise. Add one only when all of these hold. This site cannot check them; they are release gates of the product repository and the owner.

1. The source at the release tag is accepted (exact commit and tree recorded).
2. The artifacts are signed, and the signature has been verified.
3. `sha256` and `sizeBytes` were computed from the **exact file** being uploaded, and they match the installer manifest and the installed executables.
4. Native x64 and ARM64 acceptance is recorded for every architecture listed.
5. The licence review (including WiX) is cleared.
6. The owner has approved publication.

Then edit `data/releases.json`, run `composer test`, and deploy through the reviewed manual release path. Never publish by uploading a file alone.
