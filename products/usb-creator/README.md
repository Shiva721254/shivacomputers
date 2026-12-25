# Shiva USB Creator (`products/usb-creator/`)

Standalone, zero-dependency .NET 10 technician utility for creating a bootable **Shiva Rescue OS** USB stick (with an optional `SHIVA-TOOLS` partition carrying `ShivaAssist.exe` + `SHA256SUMS.txt`).

- **100% Shiva Computers code — zero GPL/third-party tools** (no Rufus, no Ventoy, no external NuGet packages in product code).
- **Strict safety guards:**
  - Only allows removable **USB** disks (`BusType == USB`).
  - Strictly blocks system/boot disks (`IsSystem` / `IsBoot`).
  - Requires hybrid MBR boot signature (`0x55 0xAA`) and optional `SHA256SUMS` verification before writing.
  - Requires explicit typed confirmation (`ERASE DISK <N>`) and Administrator elevation.
  - Performs full **SHA-256 read-back verification** after writing.
- **Bilingual:** English default (`--lang en`) and formal Dutch (`--lang nl`).

## Usage

```powershell
# 1. List safe removable USB drives
.\ShivaUsbCreator.exe list

# 2. Verify Rescue OS ISO + SHA256SUMS
.\ShivaUsbCreator.exe verify --iso "$env:LOCALAPPDATA\ShivaComputers\rescue-os-release-1\shiva-rescue-os-0.2.1-amd64.iso" --sums "$env:LOCALAPPDATA\ShivaComputers\rescue-os-release-1\SHA256SUMS"

# 3. Create technician USB (run PowerShell as Administrator)
.\ShivaUsbCreator.exe create --iso "$env:LOCALAPPDATA\ShivaComputers\rescue-os-release-1\shiva-rescue-os-0.2.1-amd64.iso" --sums "$env:LOCALAPPDATA\ShivaComputers\rescue-os-release-1\SHA256SUMS" --tools "$env:LOCALAPPDATA\ShivaComputers\shiva-assist-internal" --disk 2
```

## Build & Test

```powershell
cd products/usb-creator
dotnet build ShivaUsbCreator.slnx -c Release
dotnet test tests/ShivaUsbCreator.Tests -c Release
```
