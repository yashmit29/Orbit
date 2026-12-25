# Orbit for Alienware m16 R2

Orbit is a Windows 11 x64 control center for the m16 R2 with the Core Ultra 7 155H, RTX 4060 Laptop GPU and advanced RGB keyboard. Its optional one-time setup enables automatic hardware access. The dashboard and games run with normal user permissions. This is an independent, unsigned build. The hardware write paths are experimental.

## Getting started

From a source checkout, open PowerShell in the repository folder and run the following commands on Windows with .NET Framework 4.8 installed.

```powershell
.\build.ps1 -Test
.\bin\Orbit.exe
```

You can also [download Orbit.exe from the latest release](https://github.com/yashmit29/Orbit/releases/latest/download/Orbit.exe). Open it normally from the account you use to play.

## First run

1. At the hardware access prompt, choose **Yes** and approve Windows setup once with your own administrator account. Setup places a protected copy in Program Files and registers an on-demand task for your Windows account. Opening the same download again starts the installed dashboard and connects automatically. Only the helper runs elevated. It reads sensors until you request a change. Choose **No** for one-session elevation or **Cancel** for monitoring with limited sensors.
2. Check **Performance → Monitor**. It keeps the last two minutes of temperatures and fan RPM in memory. On the test laptop, both firmware ratings were 6,000 RPM. The live fans exceeded those ratings briefly, so the RPM chart extends to 7,200.
3. Use **Support → Memory** for private working set by process. The footer uses the same type of memory for Orbit. A hidden-window test is only an estimate of everyday use. The Windows desktop, drivers and shared libraries can affect the results.
4. Check **Support → Health check** and save a report if useful. The report includes system and device details. Review it before sharing. Driver scan is a separate, user-initiated online Windows Update query. Review any installations yourself in Windows Settings. Dell's catalog can list extra packages.
5. Exit Orbit to end both processes. Profile edits are saved under `%LOCALAPPDATA%\OrbitM16\profiles.json`. The save icon saves early. Switching between the four profiles changes the editor only.

To open in monitoring mode directly, run `.\Orbit.exe --monitor`. To update, close the dashboard and open the new download, then approve setup for that build. To remove automatic access, close the dashboard and run `.\Orbit.exe --remove` from the downloaded copy. Approve removal of the task and installed executable. Your local profiles are kept.

## Controls and verification

**Live CPU clock** shows the fastest core's estimated active clock over the latest two-second interval. It needs two counter readings, so the first sample shows “Sampling…”. No administrator prompt is needed for this reading. On the Core Ultra 7 155H, the basic Windows power API returned fixed nominal speeds of 1,400, 900 and 700 MHz for different core types. Orbit multiplies each logical processor's nominal MHz by its own Windows processor performance percentage, allowing values above 100% for turbo, and reports the fastest result. It's an interval estimate, so a system-wide average or an instantaneous hardware monitor can differ. If counters are unavailable, the app does not substitute the base clock. The read-only `--clock-test` option records five estimates to `clock.txt` alongside the executable.

**AWCC cyan** reproduces the saved Static Default Blue color. Select Keys, Ring or Lid, click AWCC cyan and use Solid with 100% brightness for the original RGB value `#00F0F0`. In Per key mode, paint individual keys or choose All keys. Apply when ready. Picking a color leaves the other zones and brightness unchanged.

| Area | What Orbit does | How to check |
| --- | --- | --- |
| Cooling | Select Balanced, Performance, Cool, Quiet or Full speed. Presets are firmware modes and can remain selected after exit. | Note the original mode. Try a preset, watch the returned mode and RPM, then reselect the original. Avoid simultaneous fan controllers. |
| Custom cooling | Drag the six points for each fan, use the arrow keys after selecting a point, or set two fixed boosts. Click Apply. Orbit checks the returned boosts. | A boost of 0% leaves the firmware baseline. 100% requests maximum boost. Exact RPM depends on the firmware. The live test verified distinct boost readbacks and a physical RPM increase on both fans. |
| GPU | Change NVIDIA P0 graphics and memory offsets in MHz. Load current, zero sliders, and restore previous are separate actions. | Check both live offsets first. Close competing tuners such as MSI Afterburner. The full driver limits include unstable values. Do not assume an endpoint is safe. Avoid clock changes unless you accept the risk of crashes and data loss. |
| CPU | Change plugged-in boost policy in the current Windows power plan. This can trade peak performance for heat reduction. | The setting persists. Restore session start before closing if you want to undo it. Battery settings are untouched. Voltage and multiplier controls are locked on this CPU. |
| AlienFX | Paint 85 keys or key groups, use built-in effects, and set the ring and lid. Choose a color, then click a group or key in Per key mode. | Test the keyboard and chassis separately. “Sent” confirms a USB transfer only. Check the physical lights. Wave and Spectrum can ignore manual colors and brightness. No persistent power-button slots are changed. |
| Library | Choose a local game executable and cycle its cooling, lighting and plugged-in CPU boost settings. | Orbit detects a listed game launched from Steam or another local path while Orbit is open. The library shows the active game session and offers **Restore settings**. Custom cooling uses the active Orbit profile's fan settings. |
| Support | Read battery capacity, storage, graphics drivers, network links, device errors, security status, lighting interfaces and controller processes. | This is a Windows status check. For an offline hardware test, use the Dell F12 boot diagnostics. |

### Failure handling

Orbit requests maximum boost on both fans in custom mode at a CPU reading of 95°C or GPU reading of 85°C. These are app choices, not manufacturer limits. Missing thermal data or rejected boost commands trigger an attempt to return to the earlier preset. If another controller selects a preset, Orbit releases custom control. Automatic cooling selects Balanced.

Session GPU changes are checked against the driver. A partial write triggers an attempt to roll back both offsets. If a temperature is missing or reaches 86°C, the helper attempts to restore the previous offsets. It retains the values observed before the first change, which could already include another tool's overclock.

Disconnect, normal exit or a lost connection makes the helper attempt to release custom cooling and restore session GPU settings. It also times out after eight seconds waiting for the next request. Hardware hangs, sleep, abrupt power loss, conflicting software or terminating the helper can prevent cleanup. If control is uncertain, stop demanding workloads, return to a firmware preset and verify the readings before continuing. Lighting and Windows boost changes are separate.

### Live game FPS

Open **Performance → Monitor → Game FPS**. Use **Get PresentMon** to find the official PresentMon 2.x console executable and **Select PresentMon** to choose it. Add the actual game executable to Orbit’s Library. Orbit detects its running process even if you start it from Steam or another launcher. The chart shows two minutes of presented FPS while Orbit is open, and **Thermals** switches back to temperature and fan history.

Orbit reads PresentMon output in memory, using the swap chain with the most captured frames in each sample. The chart leaves gaps when frames are unavailable. PresentMon runs with Orbit’s user permissions. Windows may require the account to have permission to collect performance logs.

### CPU thermal limit

Open **Performance → CPU power** and connect the hardware helper to view the firmware's current TCC offset, activation temperature, and available range. A larger offset lowers the temperature at which the CPU starts to throttle. Choose an offset and select **Apply TCC offset** to confirm the change. Orbit checks the value reported by the firmware after writing. The setting may persist after Orbit exits. Dell also exposes **TCC Activation Offset** in the m16 R2 BIOS setup.

### Game sessions and shortcuts

Orbit checks running processes every two seconds for the exact executable paths saved in its library. It applies the game settings when a matching game starts, including launches from Steam. It restores CPU boost and firmware cooling when the game exits, when you choose **Restore settings**, or when you close Orbit normally. Custom cooling uses the active profile's fan curve or fixed boost at the time the game starts. For a launcher that hands off to a different executable, add the game executable itself. Abrupt termination can leave the Windows boost or firmware setting in place.

Apply a baseline scene in AlienFX before a game if you want automatic game lighting. Orbit remembers the last scene it successfully sent to each lighting device while it is open and restores it when the game ends. If the current lighting is unknown, Orbit reports that it cannot apply a game scene safely. Game cooling starts from a firmware preset such as Quiet or Balanced so Orbit can restore it afterward.

In **Support**, choose a cooling preset for **Ctrl+Alt+F1**. The shortcut works while Orbit is open and connected. It applies the selected preset. Dell's Fn+F1 Performance Boost override remains a separate feature.

Choose **Check for updates** in Support to look up the latest stable GitHub release. Orbit opens the release page for the notes and download. Close Orbit and open the new copy to approve the update.

## After removing Dell software

The keyboard, ring and lid responded in the [live checks](validation/README.md). Version 0.1.1 enables brightness on the ring and lid separately before sending colors. The tests used static colors on the two live chassis zones. Other effects, the full per-key map, and persistence through sleep have not been individually verified.

On the m16 R2 with BIOS 1.25.0, Orbit reconnected automatically after AWCC, SupportAssist and their related services were removed and Windows was restarted. The dashboard showed both temperatures and fan speeds, and firmware readback confirmed Quiet → Balanced → Quiet. The laptop owner also confirmed that RGB worked. The earlier manual fan and GPU offset checks were performed with AWCC installed. See the [live checks](validation/README.md).

- Test the controls you rely on with other tuners closed. Check lighting and fan readings after a reboot and sleep/resume. Check that restoring your settings works. Keep the [m16 R2 driver and AWCC downloads](https://www.dell.com/support/product-details/en-us/product/alienware-m16-R2-laptop/drivers) available.
- AWCC handles additional features including overlay, proprietary peripheral configuration, some keyboard shortcuts, game integrations and firmware updates. Orbit does not provide full parity. It does not provide CPU undervolting, CPU multiplier adjustment, RAM overclocking or arbitrary fan RPM.
- SupportAssist provides [Dell-specific diagnostics, predictive support and support workflows](https://www.dell.com/support/contents/en-us/article/product-support/self-support-knowledgebase/software-and-downloads/support-assist/supportassist-for-home). Orbit does not make support cases, predict part failures, perform malware remediation, or replace [Dell OS Recovery](https://www.dell.com/support/kbdoc/en-us/000177401/restore-your-system-using-dell-supportassist-os-recovery).
- Dell TechHub, instrumentation, analytics, notifications and update components can serve multiple apps. Orbit groups them by process name for inspection. Group totals are estimates and do not indicate how much RAM an uninstall will save. Leave device drivers, shared services and recovery components alone unless their dependencies are understood.
- If you later decide to uninstall an app, use its normal Windows uninstaller, one app at a time, then restart and recheck. See [Dell's SupportAssist instructions](https://www.dell.com/support/kbdoc/en-us/000130387/dell-supportassist-formerly-dell-system-detect-overview-and-common-questions) and [AWCC reinstallation guide](https://www.dell.com/support/contents/en-us/videos/videoplayer/how-to-reinstall-alienware-command-center-awcc/6325262212112). Orbit never stops or removes Dell services.

## Build and validation

Run `.\build.ps1 -Test` in PowerShell on Windows with .NET Framework 4.8. The script uses the 64-bit Framework C# compiler and built-in WPF libraries. Close any running copy before rebuilding. No third-party packages are downloaded. The generated icon is embedded. The executable is self-contained apart from Windows, .NET Framework and the installed NVIDIA driver.

To sign a release, provide `-SigningThumbprint` for a code signing certificate in the current user's Personal certificate store and `-TimestampServer` for its Authenticode timestamp server. The build verifies the signature and timestamp before running the tests. Record the SHA-256 after signing so it matches the downloadable executable.

The test suite checks interpolation, independent channels, sensor failures, rejected writes, GPU rollback, serialization, and RGB report construction. It renders nine views to `bin\page-*.png`. Additional read-only options are `--probe` for device capabilities, `--health` for local diagnostics, `--cached-drivers` for the local Windows Update cache, and `--smoke` for a hidden window and an unelevated helper connection. These checks write text outputs beside the executable. The normal desktop app does not require an administrator session. The hardware worker runs only on request.

### Interface references

- [T-Troll’s Alien Tools](https://github.com/T-Troll/alien-tools) and [AlienFan WMI protocol](https://github.com/T-Troll/alienfx-tools/blob/master/alienfan-tools/alienfan-SDK_v2/alienfan-controls.h) informed the thermal interface. No third-party controller binary is bundled.
- [Elizafox’s m16 R2 lighting protocol notes](https://gist.github.com/Elizafox/4deed29330afab0f71ff16b179a7e8f0) describe the per-key keyboard and AW-ELC. Orbit restricts transfers to the observed vendor collections on USB 0D62/D2B1 and 187C/0551.
- [NVIDIA Management Library](https://docs.nvidia.com/deploy/nvml-api/latest/api/group__nvmlDeviceQueries.html) supplies GPU telemetry and offset limits. [Intel XTU compatibility](https://www.intel.com/content/www/us/en/support/articles/000057552/processors/intel-core-processors.html) limits CPU tuning.
- [Windows Update Agent](https://learn.microsoft.com/windows/win32/api/wuapi/nf-wuapi-iupdatesearcher-search) supplies the driver search. [Windows private memory counters](https://learn.microsoft.com/windows/win32/api/psapi/ns-psapi-process_memory_counters_ex2) supply the footer.
