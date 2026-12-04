# FanControl.GigabyteWMI (AORUS 15 9KF)

A **[FanControl](https://github.com/Rem0o/FanControl.Releases)** plugin providing fan control, RPM monitoring, and temperature sensing for **Gigabyte / AORUS laptops** via ACPI WMI (`GB_WMIACPI`).
A dedicated fix for the GIGABYTE AORUS 15 9KF (i5-12500H / RTX 4060).

![Target Framework](https://img.shields.io/badge/.NET%20Framework-4.8-blue)
![License](https://img.shields.io/badge/license-MIT-green)

---

## 💻 Hardware Compatibility

### ✅ Verified Test Machine

This plugin is a fork of the original [justin-mecham/FanControl.GigabyteWMI](https://github.com/justin-mecham/FanControl.GigabyteWMI) with extensive fixes for the AORUS line. It has been tested on:

| Model | CPU | GPU | BIOS | OS |
| :--- | :--- | :--- | :--- | :--- |
| **GIGABYTE AORUS 15 9KF** | Intel Core i5-12500H | NVIDIA GeForce RTX 4060 | FB13 | Windows 11 PRO |

### ⚠️ Compatibility Notice

> [!WARNING]
> **Compatibility with other Gigabyte models is UNTESTED and UNCONFIRMED.**
> 
> Different Gigabyte laptop lines and BIOS revisions often use varying Embedded Controller (EC) register layouts and WMI behaviors. **Use at your own risk.**

To check if your laptop exposes the basic WMI interface, run in an Administrator PowerShell (no plugins required):
```powershell
Get-WmiObject -Namespace "root\WMI" -Class "GB_WMIACPI_Set"
```

### 🛠️ What was fixed in this fork?
1. Independent CPU/GPU Control: The original plugin mirrored the CPU and GPU sliders. On the AORUS 15 9KF, the fans are independent hardware channels. This fork properly splits SetFixedFanSpeed (CPU) and SetGPUFanDuty (GPU), allowing you to control each fan separately.

2. RPM Byte Swap Fix: The FB13 firmware returns RPM values with swapped High/Low bytes (e.g., showing 54000 RPM instead of 1500 RPM). Added a SwapRpmBytes() function to display correct real RPM.

3. RPM Channel Swap: WMI channels on the AORUS 15 9KF are crossed. The plugin now correctly maps getRpm1 to the GPU fan and getRpm2 to the CPU fan.

4. Watchdog Timer: If FanControl crashes or is closed unexpectedly, the plugin will automatically return the fans to BIOS Auto mode after 60 seconds, preventing the fans from getting stuck at 100%.

5. Log Rotation: The debug log file will now auto-truncate if it exceeds 1MB to save disk space.

6. Watchdog False Positive Fix: The background worker now receives a "Ping" from the UI on every tick. This prevents the 60-second watchdog from accidentally restoring Auto mode when the FanControl window is closed but running in the background.

### 🚀 Installation
1. Download the latest FanControl.GigabyteWMI.dll from the [Releases](https://github.com/bydbi-opt/FanControl.GigabyteWMI/releases/tag/Plugin) tab.

2. Close FanControl completely.

3. Copy the .dll into your FanControl/Plugins/ folder:

```path
FanControl/
├── Plugins/
│   └── FanControl.GigabyteWMI.dll
└── FanControl.exe
```
4. (If needed) Right-click FanControl.GigabyteWMI.dll -> Properties -> Check Unblock -> OK.

5. Start FanControl. The new Gigabyte fan controls and sensors will appear automatically.

[!NOTE]
It is recommended to set the minimum and maximum speed limits manually in the FanControl card settings instead of using the automatic "Calibrate" function, due to the discrete 16-step hardware duty table.

### 🔬 How It Works
The plugin interfaces directly with Gigabyte's ACPI WMI namespace (root\WMI -> GB_WMIACPI_Set / GB_WMIACPI_Get):

16-Step Hardware Duty Table: Maps 0%-100% duty cycles to Gigabyte's hardware register values extracted from ComData.dll:
[57, 68, 80, 91, 103, 114, 125, 137, 148, 160, 171, 183, 194, 206, 217, 229]

Mode Switching: Manual fixed control requires both SetFixedFanStatus=1 and StepFanStatus=1 — with step status cleared the EC silently ignores SetFixedFanSpeed.

Hysteresis Bands: CPU and GPU tiers are managed by FanControl curves with a recommended hysteresis of 4°C to prevent fan thrashing.

### ⚠️ Disclaimer
This plugin is an independent open-source tool and is not affiliated with or endorsed by Gigabyte Technology Co., Ltd.
Modifying fan profiles carries inherent hardware risks. Ensure proper cooling curves are set to prevent thermal throttling or overheating.

### 📄 License
Distributed under the [MIT License](LICENSE).
