# System tests

`test-vm.sh` boots the ISO in QEMU with UEFI firmware (optionally Secure Boot with Microsoft keys) and a virtual
customer NVMe disk, and fails if a single byte on that disk changed during the session (release gates G0/G1).

```bash
tests/SystemTests/test-vm.sh out/shiva-rescue-os-0.2.0-amd64.iso [--secure-boot] [--headless]
```

Physical-device results are recorded per model in `docs/test-results/`.
