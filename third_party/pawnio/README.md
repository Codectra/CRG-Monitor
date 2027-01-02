# PawnIO modules

Signed modules from [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules) by namazso and contributors. The files must stay exactly as they are, any change breaks their signature.

| File | Used for |
|---|---|
| `AMDFamily17.bin` | temperature of AMD Ryzen processors |
| `AMDFamily10.bin` | temperature of AMD processors before Ryzen |
| `IntelMSR.bin` | temperature of Intel processors |
| `SmbusPIIX4.bin` | temperature of memory modules over the SMBus of AMD boards |
| `SmbusI801.bin` | temperature of memory modules over the SMBus of Intel boards |
| `LpcIO.bin` | sensors connected to the motherboard through a Nuvoton or ITE chip, for example water temperature |

They are identical to the copies in [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) at its commit `75e0106f` (30 August 2026). Their source code is in the PawnIO.Modules repository, in files with the same names and the ending `.p`.

The modules are licensed under LGPL-2.1-or-later, see [COPYING.LGPL-2.1.txt](COPYING.LGPL-2.1.txt). The MIT license of CRG Monitor does not apply to them. You can replace them with your own signed builds, the service loads them from its own folder.

The PawnIO driver itself is not included. The installer and the portable version download it from its author, from [PawnIO.Setup](https://github.com/namazso/PawnIO.Setup).
