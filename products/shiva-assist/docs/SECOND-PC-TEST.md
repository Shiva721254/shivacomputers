# Shiva Assist 0.2.0: second-PC test guide

This is the last test before the first public release. It replaces the older "test checklist (Phase A)".
Total time: about 60 minutes. Write **OK** or **NOT OK + what you saw** after every step, and take a
screenshot of every NOT OK.

**Why a second PC?** CI proves the code builds and the tests pass on a clean GitHub runner. It cannot prove
that a real customer PC (other drivers, other language, other programs) behaves the same. This test is that proof.

## Part 0: Get the test build (10 min, on your own PC)

1. Open GitHub → `Shiva721254/shivacomputers` → **Actions** → **shiva-assist · CI** (left column).
2. Click **Run workflow** (right). Branch: **develop**. Keep **Full run** ticked. Click the green **Run workflow**.
3. Wait until the run has a green tick (about 15-20 minutes).
4. Open the run. Under **Artifacts**, download:
   - `shiva-assist-win-x64` (the three programs, for Part A);
   - `shiva-assist-installer-lab` (the installer test, for Part B).
   Chrome may block the zip because it is unsigned: press Ctrl+J and choose **Keep**, or use Edge.
5. Copy both zips to a USB stick.

## Part A: Prepare the second PC (5 min)

1. On the second PC: Start → type **restore point** → **Create a restore point** → **Create…** → name it
   `before-shiva-assist`. (If the button is grey: select drive C:, **Configure**, **Turn on system protection**.)
2. Make a folder `C:\ShivaAssistTest` and unzip `shiva-assist-win-x64` into it. The three files
   `ShivaAssist.exe`, `ShivaAssistAgent.exe` and `ShivaAssistCli.exe` must be in the same folder.
3. Put 3 or 4 unimportant files in the Recycle Bin (you will empty it in step 15).

## Part B: Start and look (5 min)

4. Double-click `ShivaAssist.exe`. Windows SmartScreen says "Windows protected your PC": click **More info** →
   **Run anyway**. (Expected: the app is not signed yet.)
5. Windows asks for administrator permission (UAC): click **Yes**.
   Expected: the window opens within 5 seconds, cream background, green buttons, no error.
6. Switch the language to **Nederlands**, then back to **English**. Expected: every text changes; no English
   left on the Dutch screens.
7. Make the window small and then large. Expected: nothing overlaps or is cut off.

## Part C: Scan (5 min)

8. On **Overview**, keep all areas ticked and click the big scan button. Expected: progress is visible.
9. Note the scan time: ____ seconds. Expected: under 3 minutes. The results (**PC health**) open by itself.
10. Open three findings. Expected: title, cause and advice are understandable for a customer.
11. Check: does anything say "healthy" that you know is broken on this PC? (Expected: no. Grey "unknown" is fine.)

## Part D: Reports (3 min)

12. Click **Save as PDF…**, save it, open it. Expected: colours, Dutch accents (switch to NL first if you like),
    all findings present.
13. Save the technical report (JSON). Expected: it saves without an error.

## Part E: Safe repairs, Low risk only (15 min)

After each one, the result must say **Fixed** (or **Improved**).

14. **Flush DNS** (on its finding card in **PC health**, if the scan offered it; otherwise skip).
15. **Empty the Recycle Bin** (**Optimize** → **Free up space**). Expected: the bin is empty afterwards.
16. **Clean old temp files** (same card). Expected: a size is shown before cleaning.
17. **Quick fix: restart Explorer** (**Optimize** → **Free up space**, card **Quick Windows fixes**). Expected: the taskbar disappears
    and comes back within a few seconds.
18. **Startup programs** (**Optimize** → **Startup apps**): switch off one unimportant program (for example a chat app). Then open
    **History and help** → **Undo changes** → click **Undo** on that entry. Expected: the message says
    "Undo finished. Scan again to confirm…" and Task Manager → Startup apps shows the program enabled again.
19. Open **History and help** → **Repair history**. Expected: every repair from steps 14-18 is listed with date and result.

## Part F: Large files and software pages (5 min)

20. **Optimize** → **Large files** → **Find large files**. Expected: files of 100 MB or larger are listed; **Open folder** opens
    Explorer. (It never deletes anything.)
21. **Updates and apps**: the program list appears. Open **Program updates** and click **Check program updates**. Expected: a list of program
    updates, or a clear message if WinGet is missing. Do **not** update or uninstall real programs on this PC.

## Part G: Stress and read-only mode (3 min)

22. Start a scan and close the window while it runs. Open the app again. Expected: it opens normally.
23. Close the app. Open PowerShell in `C:\ShivaAssistTest` and run `.\ShivaAssist.exe --read-only`.
    Expected: a "Read-only · changes nothing" badge, and no repair buttons.

## Part H: Installer (optional, VM only, 10 min)

Only in the Parallels VM with a snapshot, because this installs Shiva Assist into Program Files.

24. Unzip `shiva-assist-installer-lab` into one folder. Run `ShivaAssistSetupLab.exe`, approve UAC, wait.
    Expected: install finishes, a **Shiva Assist** Start menu shortcut exists and opens the app.
25. Settings → Apps → Installed apps → **Shiva Assist** → **Uninstall**. Expected: it is removed; the folder
    `%LOCALAPPDATA%\Shiva Assist` (your history) is still there.
26. Restore the VM snapshot.

## Report back

Send the list with OK / NOT OK, the screenshots of every NOT OK, the scan time and the PDF.
Do **not** use the Medium-risk repairs (system files, Windows Update reset, network reset, uninstall)
on the second PC: those were tested in the VM and need a restore point plus a technician's judgement.
If something went wrong: Start → **Create a restore point** → **System Restore** → `before-shiva-assist`.
