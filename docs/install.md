# Installing PhysioVR

PhysioVR is a prototype for use under the supervision of a physiotherapist. It is not a medical device.

## Before you start
The installer contains only PhysioVR. Each PC also needs:
- Windows 10 or 11 (64-bit) and a graphics card that supports PC VR
- a Meta Quest headset, set up with a Meta account
- the Meta Horizon Link app, installed from Meta and signed in
- the headset connected with Link
- Meta Horizon Link set as the active OpenXR runtime, in the settings of the Link app

## Install
1. Run `PhysioVR-Setup-<version>.exe`.
2. **Windows may warn you.** The installer is not signed, so SmartScreen can show "Windows protected your PC". Continue with **More info > Run anyway** only if you got the file from this project's own releases page or built it yourself. A managed clinic PC may block it; ask your IT administrator.
3. Choose who to install for:
   - **All users** needs an administrator. The app goes into `Program Files`.
   - **Only me** needs no administrator. The app goes into your own user profile.
4. Accept the license, then choose the program folder and the patient-data folder.
5. Finish. A desktop shortcut and starting the app are optional.

## Patient-data folder
- The default is `C:\ProgramData\PhysioVR\Data` for **All users**, and `%LocalAppData%\PhysioVR\Data` for **Only me**.
- Choose a folder on this PC that is used only for PhysioVR, not a network or cloud-synced folder.
- With **All users**, every Windows user of this PC can open and change files in this folder. Give Windows accounts on the PC only to people who may see the data.
- Include the folder in your backups. The installer makes no backup.
- The chosen path is the only line in `datapath.txt`, in the program folder. To use another folder later, close PhysioVR, move the data yourself, then run the installer again and choose the new folder.

## Upgrade
Close PhysioVR and run the newer installer. It suggests the folders you chose before and keeps the data. If you choose a different data folder, the existing data is **not** moved.

## Uninstall
Use **Windows Settings > Apps > Installed apps > PhysioVR**. This removes the app and `datapath.txt`.

**Patient data is not deleted.** It stays in the patient-data folder until you delete it yourself. If you used a folder other than the default, choose it again when you reinstall.

## Silent install
```
PhysioVR-Setup-0.2.0.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /ALLUSERS /DATADIR="D:\PhysioVR\Data"
```
- `/ALLUSERS` needs an administrator; `/CURRENTUSER` does not.
- `/DIR="..."` sets the program folder. `/LOG="..."` writes a log file.
- `/DATADIR` must be a full path. Without it, an upgrade keeps the current data folder and a new install uses the default.
- An exit code other than 0 means the installation failed.

## Build the installer from source
You need Unity 6000.7.0f1 with Windows build support, and [Inno Setup 6](https://jrsoftware.org/isdl.php) (6.3 or later). Close the project in the Unity Editor, then run this from the project folder:
```
powershell -ExecutionPolicy Bypass -File Installer\build.ps1
```
- The result is `Installer\Output\PhysioVR-Setup-<version>.exe`, using the app's version unless `-Version` is given.
- `-SkipUnity` packages the app that is already in `Builds\Windows`.
- `-UnityPath "..."` is for a Unity Editor in another location.
- If the Unity build fails, see `Logs\installer-build.log`.
