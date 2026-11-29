# ADR-0008: Windows PE host: managed, PowerShell or native

**Status:** Open (decide in Release 2, after prototyping in phase 05)  
**Date:** 2026-11-15 (revised)

## Context

Windows PE offers a restricted API set. WinPE-NetFx provides a subset of .NET Framework 4.5; WPF is not supported.
Modern .NET and Avalonia are not supported by Microsoft in Windows PE. Microsoft's guidance for Windows PE apps is
native C/C++ without MFC or ATL.

## Options

1. **PowerShell agent** using WinPE-PowerShell and WinPE-DismCmdlets. Fast to write; limited UI.
2. **.NET Framework 4.x agent** on WinPE-NetFx. Some code sharing; unsupported APIs must be avoided.
3. **Native C/C++ host.** Most robust; more work.
4. **Self-contained modern .NET.** Prototype only; not supported by Microsoft.

## Constraint for every option

The Windows PE host must use the same workflow schema, action IDs, tool manifest format and report contract
(shiva.rescue.scan/1.x) as the managed core, so the technician experience and reports stay identical.

## Next step

Build `build/WindowsPE/Build-WinPE.ps1`, boot the image on the hardware matrix and measure options 1–3.
