# Linux rescue image

Debian 13 live-build configuration for the primary rescue environment.

```bash
sudo build/Linux/build-iso.sh --hash-key-file ~/shiva-hash.key   # Debian 13 host or container, root
```

- `auto/`, `config/`: live-build configuration (packages, hooks, files placed in the image)
- `config/includes.chroot/usr/local/sbin/shiva-readonly-guard` + `etc/udev/rules.d/60-shiva-readonly.rules`:
  kernel-level read-only protection of customer disks (ADR-0007)
- The build publishes the technician tool and copies `configuration/` and `workflows/` into
  `/usr/local/share/shiva-rescue/Configuration` inside the image (ADR-0011).

CI builds the ISO on tags and on manual request (`.github/workflows/ci.yml`).
