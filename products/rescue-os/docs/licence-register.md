# Licence register

Every component that ships on the Shiva Rescue OS media is listed here **before** it is added.
Until the review for release gate G3 is complete, the media is for internal use by Shiva Computers technicians
only and is not sold or given to third parties (development plan, section 9).

| Component | Version / source | Licence | Used for | Since | Review |
|---|---|---|---|---|---|
| Shiva Rescue technician tool | this repository | Proprietary (Shiva Computers) | Scan, reports | R0 | n/a |
| .NET runtime (bundled in the tool) | Microsoft, 10.0 | MIT | Runtime | R0 | ☐ |
| Debian 13 base system | deb.debian.org | DFSG licences (mixed, mostly GPL) | Live system | R0 | ☐ |
| Linux firmware (non-free-firmware) | Debian | Redistributable, per vendor | Wi-Fi, GPU, CPU microcode | R0 | ☐ |
| live-build | Debian | GPL-3.0+ | Build only (not shipped) | R0 | n/a |
| smartmontools | Debian | GPL-2.0+ | SMART/NVMe health | R0 | ☐ |
| nvme-cli | Debian | GPL-2.0 | NVMe tools | R0 | ☐ |
| util-linux (lsblk, blockdev, blkid) | Debian | GPL-2.0+ and others | Disk inventory, read-only guard | R0 | ☐ |
| Memtest86+ | Debian | GPL-2.0 | Memory test (boot menu) | R0 | ☐ |
| GRUB, shim-signed | Debian | GPL-3.0+ / BSD-2-Clause | UEFI and Secure Boot | R1 | ☐ |
| Ventoy | ventoy.net | GPL-3.0 | Prototype media only | R0 | ☐ |
| Avalonia UI (incl. Avalonia.LinuxFramebuffer for kiosk mode) | NuGet, 12.2.1 | MIT | Technician GUI | R1 | ☐ |
| SkiaSharp, HarfBuzzSharp (native, pulled in by Avalonia) | NuGet | MIT | GUI rendering and text shaping | R1 | ☐ |
| Inter font (Avalonia.Fonts.Inter) | NuGet, 12.2.1 | Package MIT; embedded Inter font SIL Open Font License 1.1 | GUI font | R1 | ☐ |
| Microsoft.Data.Sqlite | NuGet, 10.0.16 | MIT | Job database | R1 | ☐ |
| SQLitePCLRaw (bundle_e_sqlite3) | NuGet, 2.1.14 | Apache-2.0 | SQLite access layer and native library | R1 | ☐ |
| SQLite (inside SQLitePCLRaw's e_sqlite3) | sqlite.org | Public domain | Job database engine | R1 | ☐ |
| Avalonia.BuildServices | NuGet (pulled in by Avalonia) | MIT | Build only (not shipped); sends anonymous build telemetry unless `AVALONIA_TELEMETRY_OPTOUT=1` | R1 | n/a |
| Windows PE + ADK | Microsoft | Microsoft licence terms | Windows repair (R2) | R2 | ☐ |
| GNU ddrescue | Debian | GPL-3.0+ | Imaging failing disks | R2 | ☐ |
| TestDisk / PhotoRec | Debian | GPL-2.0+ | File recovery | R2 | ☐ |
| Microsoft Safety Scanner | Microsoft download | Microsoft licence terms | On-demand malware scan; downloaded per job, expires after 10 days | R2 | ☐ |
| Sysinternals utilities | Microsoft download | Sysinternals licence terms (no transfer to third parties) | Technician use on supported devices; not on distributed media | R2 | ☐ |
| DaRT | n/a | Legacy | **Excluded** from the build | n/a | n/a |

## Obligations for distribution (only relevant after G3)

- **GPL components:** provide the corresponding source code, or a written offer, with any distributed copy.
  Keep licence texts on the media (`/usr/share/doc/*/copyright` is included by Debian).
- **Windows PE:** use only for deployment and recovery; check the ADK licence before any distribution.
- **Proprietary tools:** include only with written permission or a licence that allows commercial use.
