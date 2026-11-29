# Tools

Third-party tools that ship on the shared partition (`Tools/` on the rescue drive) are listed in
[`sources.json`](sources.json): official source, version, licence, whether redistribution is allowed, and the
SHA-256 of the verified download. Binaries are **never committed** to Git (`tools/bin/` is ignored).

Rules:

1. Download only from the official source. Verify the SHA-256 before copying the file to the drive.
2. A tool may run only after it has an entry in `configuration/tool-manifest.json` with the same SHA-256.
   The executor refuses any file whose hash does not match.
3. Tools whose licence forbids redistribution (for example Sysinternals) are used by technicians on devices they
   support, but are not placed on media that leaves Shiva Computers.
4. Tools that expire (Microsoft Safety Scanner expires 10 days after download) are downloaded fresh per job,
   never stored on the drive.
