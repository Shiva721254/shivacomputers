# Windows PE image

`Build-WinPE.ps1` builds the Windows recovery and deployment image on a Windows workstation with the Windows ADK
and the WinPE add-on (build-time only). It adds the optional components needed for WMI, scripting, PowerShell,
storage management, DISM cmdlets and BitLocker (SecureStartup), injects drivers from `drivers/winpe/amd64`, and
copies the shared configuration so Windows PE uses the same workflows and tool manifest.

**Status:** written, not yet run. Run it on a test workstation and record the result before relying on it.
The Windows PE host itself is decided in ADR-0008.

Licence: Windows PE may be used only for deployment and recovery. The image is for internal use by Shiva Computers.
