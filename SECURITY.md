# Security

## Reporting a problem

Please do not open a public issue for a security problem. Open the **Security** tab of this repository and choose **Report a vulnerability**, only the maintainers see such a report.

Write what can happen, how to repeat it, and the version of CRG Monitor and of Windows. Fixes are made for the latest release.

## What is worth a look

- `CrgMonitorTemp.exe` runs as a Windows service with the rights of the system. It takes no commands from other programs, it only publishes temperatures in shared memory that others can read but not change.
- The service talks to the hardware through the PawnIO driver and the signed modules in `third_party/pawnio`. It must never write anything that controls fans, pumps or voltages. Some of those modules could do more than read, the service does not use that.
- The installer runs as administrator. When asked to, it downloads PawnIO from its author and checks the SHA-256 of the file before running it.
- `CrgMonitor.exe` runs without administrator rights. It connects only to the releases of this repository, over HTTPS and wherever GitHub redirects it for the files, to look for a newer version and to download it after a click. The service never connects to anything.
- The portable version has no service. When the user turns on all temperatures, it asks Windows for administrator rights at every start and runs the same `CrgMonitorTemp.exe` with them from its own folder, until the strip ends. Somebody who can change the files in that folder could get those rights with the next yes of the user, so it belongs where only the user can write. If PawnIO is missing, the portable version asks and then downloads it from its author, with the same check as the installer.
- An update has to be signed. `update.txt` of every release holds the version, the SHA-256 of the installer and of the portable .zip, and for each of them an ECDSA P-256 signature of the checksum with the version. The public key is in `src/CrgMonitor.Core/UpdateKey.cs`, the private one is only on the computer of the author and never on GitHub, so access to this repository is not enough to send out an update. An older version than the installed one is never offered. The signature does not protect the first installation, and somebody who took over this repository could still hold back new versions.

A problem in PawnIO itself belongs to [its author](https://github.com/namazso/PawnIO).
