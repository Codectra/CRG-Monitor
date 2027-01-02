CRG Monitor, portable version
The load and temperature of the CPU, GPU, RAM and drive on the taskbar of Windows 10 and 11, 64-bit.
https://github.com/Codectra/CRG-Monitor

START
Unpack the .zip into a folder where you can save files, for example into Documents or on a USB drive, but not into
Program Files. Then run CrgMonitorPortable.exe. The program is not signed, so SmartScreen may warn you.
The strip appears on the taskbar. Right-click it for the menu, where you can also choose one of 14 languages.
Only one CRG Monitor runs at a time. If you have the installed version too, choose Exit in its menu first.

WHERE YOUR DATA IS
Everything is in the folder "data" next to the program, the settings are in data\settings.ini. The program writes nothing
into the registry or other folders. If you turn on "Start with Windows" in the menu, it adds the shortcut
"CRG Monitor Portable.lnk" to your Startup folder (press Win+R and enter shell:startup). Turning it off deletes it.
Keep the word Portable in the name of the program. Under another name it would behave as the installed version and keep
its settings in your Windows profile.

TEMPERATURES OF THE CPU, RAM AND MOTHERBOARD
They are off at first, because reading them needs administrator rights and the free PawnIO driver. Turn them on in the menu:
All temperatures (admin)
If the driver is missing, the program offers to download it from its author and install it. It stays in Windows until you
uninstall it in Windows Settings. Windows asks for the administrator rights every time the strip starts. They are only for the
program in the folder "temperatures", which ends with the strip. Keep the folder where only you can change its files.
If you do not want to be asked every time, use CrgMonitorSetup.exe, which installs a Windows service. On a computer with that
service the portable version shows these temperatures too, and the menu does not offer them.
The load, the GPU temperature and the temperature of NVMe drives work without all this.

NEW VERSION
The program looks for a new version once a day, which you can turn off in the menu, or when you choose "Check for updates now".
One click downloads it, checks the signature of the author, replaces the program and starts it again, your settings stay. To do
it by hand, choose Exit, download CrgMonitorPortable.zip from https://github.com/Codectra/CRG-Monitor/releases/latest and unpack
it over the old files. Your settings in the folder "data" are not in the .zip, so they stay.

ANOTHER COMPUTER
Choose Exit and copy the whole folder. If you have added the temperature of a drive and the other computer has a different
one, it shows a dash there. Remove it and add the new one. Turn on "Start with Windows" again if you want it there. If you use
the temperatures that need the PawnIO driver, the program offers the driver there too.

REMOVAL
Turn off "Start with Windows", choose Exit and delete the folder. If you have added the PawnIO driver and no other program needs
it, uninstall it in Windows Settings.
