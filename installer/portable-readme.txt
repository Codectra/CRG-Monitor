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
into the registry or other folders. Only if you turn on "Start with Windows" in the menu, it adds the shortcut
"CRG Monitor Portable.lnk" to your Startup folder (press Win+R and enter shell:startup). Turning it off deletes it.
Keep the word Portable in the name of the program. Under another name it would behave as the installed version and keep
its settings in your Windows profile.

WHAT IT CANNOT SHOW
The temperatures of the CPU, RAM and motherboard. They need a Windows service and the PawnIO driver, and those have to be
installed into Windows with administrator rights. Use CrgMonitorSetup.exe if you want them. If that service already runs on
the computer, the portable version shows them too. The load, the GPU temperature and the temperature of NVMe drives work
without it.

NEW VERSION
The menu offers a new version. One click downloads it, checks the signature of the author, replaces the program and starts it
again, your settings stay. You can turn off the check for updates in the menu. To do it by hand, choose Exit, replace
CrgMonitorPortable.exe with the one from https://github.com/Codectra/CRG-Monitor/releases/latest and keep the folder "data".

ANOTHER COMPUTER
Choose Exit and copy the whole folder. If you have added the temperature of a drive and the other computer has a different
one, it shows a dash there. Remove it and add the new one. Turn on "Start with Windows" again if you want it there.

REMOVAL
Turn off "Start with Windows", choose Exit and delete the folder.
