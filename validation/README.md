# Live hardware checks

These programs are separate from the Orbit application and from the simulated tests in `build.ps1 -Test`. They **write to the laptop**. Do not run them automatically or use them to check a different machine.

The December 17 run used an Alienware m16 R2, BIOS 1.25.0, on AC power. AWCC, Dell OC Controls and MSI Afterburner were present. Orbit's own WMI and NVIDIA code was used through its normal helper connection. Nothing was uninstalled or disabled.

| Check | Observed |
| --- | --- |
| Cooling baseline | Quiet, 3,166 CPU RPM and 2,828 GPU RPM immediately before the test |
| Fixed boost | Separate requests of 90% and 80% read back correctly. After seven seconds the fans reached 4,819 and 4,562 RPM. |
| Custom curve | Boost read back at 100% and 93%, then 100% and 92% as GPU temperature changed. The final custom sample reached 6,362 and 6,128 RPM. |
| Release and preset selection | Quiet restored. Balanced selected, independently polled, then Quiet restored and polled again. |
| NVIDIA offsets | Both P0 offsets started at zero. Four samples confirmed +15 MHz graphics and +30 MHz memory over about three seconds. Both read zero again after restoration, helper exit and the subsequent restart. |
| Keyboard | The user confirmed that keyboard lighting responded. A restore command requested solid cyan. |
| Ring and lid | The first test failed visually despite successful USB transfers. After the reboot, the combined brightness request only produced a brief blue flash on the ring. The user confirmed both zones worked in the repeated independent brightness test. The test sent off commands afterward. |

The GPU test verified driver acceptance at light load. It did not measure game stability, performance, or maximum safe offsets. No voltage, power limit, CPU boost policy, firmware or power-button LED settings were changed. The sensor and lighting paths do not use a Dell service API, but operation on a system with AWCC uninstalled was not tested.

The workspace logs are `bin/live-thermal.txt` and `bin/live-lights-cyan.txt`. A successful HID transfer does not prove visible illumination. Use the physical observations in the main guide when evaluating RGB support.
