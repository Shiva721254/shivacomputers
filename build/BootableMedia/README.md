# Bootable media

`assemble-media.sh` lays out the shared resource partition of the rescue drive and writes `MANIFEST.sha256`.
It copies files only; partitioning is done beforehand with Ventoy (Release 0) or the production layout (Release 1).

Drive layout (architecture specification, section 10): `Boot/`, `Core/`, `Tools/`, `Installers/`, `Drivers/`,
`Configuration/` (reference copy), `Reports/` (placeholder; real reports live on the encrypted SHIVA_VAULT drive).
