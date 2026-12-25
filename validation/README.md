# Live hardware checks

### v0.1.5 TCC offset and game FPS

On the m16 R2 with BIOS 1.25.0, the TCC control applied 13 °C and restored the original 12 °C. An independent firmware read confirmed 12 °C after restoration. The FPS chart detected an external Overwatch launch and displayed live readings with the PresentMon 2.6.1 console collector. After the game closed, the live reading cleared and Orbit's collector exited.

### Automatic game profiles

The installed Orbit 0.1.4 candidate detected Overwatch when its executable was launched outside Orbit. After a baseline scene was applied through AlienFX, Orbit showed the active Overwatch session with Performance cooling and the saved RGB scene. The profile remained active after the game's startup process transition. Closing Overwatch normally made Orbit report that it released the game settings and restored the earlier Balanced cooling mode. The lighting reports returned successfully during application and restoration. Physical RGB appearance was not checked during this run.

### After AWCC and SupportAssist removal

On BIOS 1.25.0 after restarting Windows, the Orbit v0.1.3 dashboard reconnected through its scheduled helper. Live readings included CPU 70 °C, GPU 56 °C and fan speeds of 2,895 and 2,716 RPM. Orbit confirmed switching Quiet → Balanced → Quiet. The laptop owner verified that RGB still worked. The physical Performance Boost key left the reported mode at Balanced during a separate check. GPU offsets and custom fan curves were verified in the earlier checks with AWCC installed.

### v0.1.3 automatic access

On December 17, 2026, one-time setup succeeded on the m16 R2 with BIOS 1.25.0. The installed executable matched the tested download candidate (SHA-256 `ab3822058ad44d18863ad3b0bf392a3f88b1c73e4fb98f593ec6daedc407da91`). Opening the downloaded copy started the installed dashboard on three consecutive launches without another approval. Each dashboard was closed normally. After each close, the task returned to Ready with exit code 0. No settings were applied during these checks.

| Launch | CPU °C | GPU °C | CPU fan RPM | GPU fan RPM |
| --- | ---: | ---: | ---: | ---: |
| First | 88 | 67 | 3,886 | 3,614 |
| First reopen | 87 | 67 | 3,942 | 3,575 |
| Second reopen | 87 | 67 | 3,963 | 3,594 |

### Earlier hardware control checks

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
