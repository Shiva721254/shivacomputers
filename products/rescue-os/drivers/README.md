# Drivers

Driver packages, organized by operating system and architecture:

```text
drivers/
  winpe/amd64/      .inf packages injected into Windows PE by build/WindowsPE/Build-WinPE.ps1 (-DriverDir)
  windows/amd64/    packages offered to installed Windows by the Driver Manager (Release 2)
```

Linux drivers come from the Debian kernel and firmware packages in the image, not from this folder.
Only add packages from the hardware vendor or Microsoft Update Catalog, record source and SHA-256 in a
`SOURCES.md` next to them, and never commit packages whose licence forbids redistribution.
Priority for Windows PE: storage controllers (Intel VMD/RST, AMD RAID) and network adapters.
