@echo off
setlocal EnableExtensions
title Voltlings for Android
cd /d "%~dp0"

set "APP=io.github.dhriti007.voltlings"
set "APK=voltlings-android.apk"
rem What the phone answers goes into this file and is read from there. It is never put on a
rem command line: a phone's name can hold characters that mean something to Windows.
set "SAYS=%TEMP%\voltlings-phone-says.txt"

echo.
echo   VOLTLINGS FOR ANDROID
echo   =====================
echo.
echo   This puts the Voltlings app on the phone at the end of your USB cable.
echo   Your files, photos and other apps are not touched.
echo.

if not exist "%APK%" (
  echo   The file %APK% is missing. It has to be in the same folder as this one.
  goto stop
)

rem ---------- Google's tool for talking to Android phones ----------

set "ADB="
if exist "platform-tools\adb.exe" set "ADB=%~dp0platform-tools\adb.exe"
if not defined ADB for %%A in (adb.exe) do if not "%%~$PATH:A"=="" set "ADB=%%~$PATH:A"
if not defined ADB if exist "%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe" set "ADB=%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe"
if defined ADB goto find

echo   Windows needs a small free tool from Google to talk to your phone:
echo   Android platform-tools, about 8 MB. It goes into this folder, nowhere else.
echo.
choice /c YN /n /m "  Download it from Google now? (Y or N) "
if errorlevel 2 goto stop
echo.
curl.exe -L --fail --progress-bar -o platform-tools.zip https://dl.google.com/android/repository/platform-tools-latest-windows.zip
if errorlevel 1 (
  echo.
  echo   The download did not work. Check your internet connection and start again.
  if exist platform-tools.zip del platform-tools.zip
  goto stop
)
tar.exe -xf platform-tools.zip
del platform-tools.zip
if not exist "platform-tools\adb.exe" (
  echo   The tool could not be unpacked. Start this again.
  goto stop
)
set "ADB=%~dp0platform-tools\adb.exe"

rem ---------- the phone ----------

:find
echo.
echo   Looking for your phone. Connect it with the USB cable and keep it unlocked.
"%ADB%" start-server >nul 2>nul
set /a TRY=0
set "SAID="

:look
set "PHONE="
set "WAITING="
set "ODD="
set /a COUNT=0
"%ADB%" devices > "%SAYS%" 2>nul
rem A phone's own name for itself is used in the commands below, so it may only be made of
rem plain letters and digits. The inner line runs when it has any other character in it.
for /f "usebackq skip=1 tokens=1,2" %%A in ("%SAYS%") do (
  if "%%B"=="device" (
    set /a COUNT+=1
    set "PHONE=%%A"
    for /f "delims=ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._:-" %%C in ("%%A") do set "ODD=yes"
  )
  if "%%B"=="unauthorized" set "WAITING=yes"
)
if %COUNT% GTR 1 goto many
if defined ODD goto odd
if defined PHONE goto found
if defined WAITING if not "%SAID%"=="waiting" (
  echo.
  echo   Your phone is asking "Allow USB debugging?". Tap Allow on the phone.
  set "SAID=waiting"
)
set /a TRY+=1
if %TRY% EQU 10 if not defined WAITING (
  echo.
  echo   No phone yet. Things to check:
  echo     - USB debugging is on. README.txt shows where for your phone.
  echo     - The phone is unlocked. If it asks what USB is for, choose File transfer.
  echo     - Samsung: Auto Blocker is off while you do this.
  echo     - The cable can carry data. Some cables only charge.
  echo   I keep looking. Close this window to stop.
)
if %TRY% GEQ 150 (
  echo.
  echo   Still no phone. If USB debugging is on and the cable is fine, Windows may
  echo   need the USB driver of your phone's maker. Google keeps a list of them:
  echo   https://developer.android.com/studio/run/oem-usb
  goto stop
)
ping -n 3 127.0.0.1 >nul
goto look

:many
echo.
echo   More than one phone is connected. Leave only one connected and start again.
goto stop

:odd
echo.
echo   The phone gives itself a name with signs in it that no phone should have.
echo   I have not touched it. Is this really your phone?
goto stop

rem ---------- whose phone it is ----------

:found
echo.
set "NAMED="
"%ADB%" -s "%PHONE%" shell getprop ro.product.model <nul > "%SAYS%" 2>nul
for /f "usebackq delims=" %%A in ("%SAYS%") do if not defined NAMED (
  set "NAMED=yes"
  echo   Found it: %%A
)
if not defined NAMED echo   Found your phone.

rem Each maker has its own names for the settings, and its own extra switches.
set "MAKER=other"
"%ADB%" -s "%PHONE%" shell "getprop ro.product.manufacturer; getprop ro.product.brand" <nul > "%SAYS%" 2>nul
findstr /i "motorola" "%SAYS%" >nul && set "MAKER=motorola"
findstr /i "realme oppo oneplus" "%SAYS%" >nul && set "MAKER=realme"
findstr /i "xiaomi redmi poco" "%SAYS%" >nul && set "MAKER=xiaomi"
findstr /i "samsung" "%SAYS%" >nul && set "MAKER=samsung"

rem The version of Android, as a number: 33 is Android 13.
set /a SDK=0
"%ADB%" -s "%PHONE%" shell getprop ro.build.version.sdk <nul > "%SAYS%" 2>nul
for /f "usebackq tokens=1" %%A in ("%SAYS%") do (
  set "ODD="
  for /f "delims=0123456789" %%C in ("%%A") do set "ODD=yes"
  if not defined ODD set /a "SDK=%%A" 2>nul
)
if %SDK% GTR 0 if %SDK% LSS 26 goto why_old

if "%MAKER%"=="xiaomi" (
  echo.
  echo   Xiaomi, Redmi and POCO: when the phone asks "Install via USB?", tap Install.
  echo   It only waits 10 seconds for you.
)

rem ---------- the app ----------

set "AGAIN="
:install
echo.
echo   Installing Voltlings...
echo   If the phone asks to scan or to install the app, say yes.
"%ADB%" -s "%PHONE%" install -r "%APK%" <nul > "%SAYS%" 2>&1
findstr /b /c:"Success" "%SAYS%" >nul
if not errorlevel 1 goto installed

echo.
echo   The phone did not accept the app. It said:
echo.
type "%SAYS%"
echo.
set "WHY=unknown"
findstr /c:"INSTALL_FAILED_VERIFICATION_FAILURE" /c:"INSTALL_FAILED_ABORTED" "%SAYS%" >nul && set "WHY=stopped"
findstr /c:"INSTALL_FAILED_USER_RESTRICTED" "%SAYS%" >nul && set "WHY=restricted"
findstr /c:"INSTALL_FAILED_UPDATE_INCOMPATIBLE" "%SAYS%" >nul && set "WHY=otherkey"
findstr /c:"INSTALL_FAILED_VERSION_DOWNGRADE" "%SAYS%" >nul && set "WHY=newer"
findstr /c:"INSTALL_FAILED_INSUFFICIENT_STORAGE" "%SAYS%" >nul && set "WHY=full"
findstr /c:"INSTALL_FAILED_OLDER_SDK" "%SAYS%" >nul && set "WHY=old"
findstr /c:"device offline" /c:"no devices" /c:"unauthorized" /c:"not found" "%SAYS%" >nul && set "WHY=gone"
goto why_%WHY%

:why_restricted
if "%MAKER%"=="xiaomi" goto why_restricted_xiaomi
echo   The phone, or a tap on the phone, said no. Start this again and watch the
echo   phone: when it asks whether to install the app, tap Install.
if not "%MAKER%"=="realme" goto stop
echo   If it never asks: switch on "Disable permission monitoring" in Developer
echo   options first.
goto stop

:why_restricted_xiaomi
echo   Xiaomi, Redmi and POCO phones want one more switch for this:
echo     Settings, Additional settings, Developer options, Install via USB
echo   The phone only lets you switch it on with a SIM card inside, mobile data on
echo   and a Xiaomi account signed in. README.txt has the steps.
echo   Then start this again, and tap Install when the phone asks.
goto stop

:why_stopped
echo   The phone's safety check stopped it, or a question on the phone was not
echo   answered. Start this again and watch the phone. If Google Play Protect
echo   asks, choose "More details", then "Install anyway".
if "%MAKER%"=="samsung" echo   On a Samsung, check that Auto Blocker is off first.
goto stop

:why_otherkey
if defined AGAIN goto stop
echo   A Voltlings from somewhere else is on the phone, and Android does not let
echo   this one replace it. I can take the old one off and put this one on.
echo   Your choices in the app start fresh. Nothing else on the phone changes.
echo.
choice /c YN /n /m "  Take the old Voltlings off the phone? (Y or N) "
if errorlevel 2 goto stop
"%ADB%" -s "%PHONE%" uninstall %APP% <nul >nul 2>nul
set "AGAIN=yes"
goto install

:why_newer
echo   A newer Voltlings is already on the phone. It stays as it is.
goto unlock

:why_full
echo   The phone is full. Make some room on it and start this again.
goto stop

:why_old
echo.
echo   This phone's Android is too old. Voltlings needs Android 8 or newer.
goto stop

:why_gone
echo   The connection to the phone was lost. Check the cable, unlock the phone
echo   and start this again.
goto stop

:why_unknown
if "%MAKER%"=="samsung" echo   On a Samsung, check that Auto Blocker is off, then start this again.
if "%MAKER%"=="xiaomi" echo   Xiaomi, Redmi, POCO: check that "Install via USB" is on, then start again.
goto stop

:installed
echo   Installed.

rem ---------- the grey switch ----------

:unlock
set "LOCKED="
rem Android 12 and older do not hold the switch back.
if %SDK% GTR 0 if %SDK% LSS 33 goto open
echo.
echo   One more question. Android keeps the Accessibility switch grey for apps that
echo   do not come from the Play Store. I can unlock it for Voltlings only.
echo   You still switch it on yourself, on the phone.
echo.
choice /c YN /n /m "  Unlock the switch for Voltlings? (Y or N) "
if errorlevel 2 goto open
"%ADB%" -s "%PHONE%" shell appops set %APP% ACCESS_RESTRICTED_SETTINGS allow <nul >nul 2>nul
rem Has it worked? The phone names the setting, or says that "allow" is what it has anyway.
"%ADB%" -s "%PHONE%" shell appops get %APP% ACCESS_RESTRICTED_SETTINGS <nul > "%SAYS%" 2>nul
findstr /c:"ACCESS_RESTRICTED_SETTINGS: allow" /c:"Default mode: allow" "%SAYS%" >nul
if errorlevel 1 (set "LOCKED=yes") else echo   Unlocked.

rem ---------- what to do on the phone ----------

:open
"%ADB%" -s "%PHONE%" shell am start -n %APP%/.MainActivity <nul >nul 2>nul
echo.
echo   Done. Now look at your phone. The app is open and shows these steps:
echo     1. Tap Open settings.
goto steps_%MAKER%

:steps_samsung
echo     2. Tap Installed apps, then Voltlings.
echo     3. Switch it on and tap Allow. Your hero is on the battery icon.
goto grey

:steps_xiaomi
echo     2. Tap Downloaded apps, then Voltlings.
echo     3. Switch it on. The phone shows a warning and makes you wait 10 seconds.
echo        Accept it, then tap Allow. Your hero is on the battery icon.
goto grey

:steps_realme
:steps_motorola
:steps_other
echo     2. Tap Voltlings. It is under Downloaded apps.
echo     3. Switch it on and tap Allow. Your hero is on the battery icon.

:grey
if not defined LOCKED goto stay
echo.
echo   The phone did not tell me that the switch is unlocked. If it is grey:
echo   tap it once, then use the tip "Is the switch grey?" in the app.
if "%MAKER%"=="xiaomi" echo   Or switch on "USB debugging (Security settings)" in Developer options
if "%MAKER%"=="realme" echo   Or switch on "Disable permission monitoring" in Developer options
if not "%MAKER%"=="xiaomi" if not "%MAKER%"=="realme" goto stay
echo   and start this again.

:stay
echo.
if "%MAKER%"=="xiaomi" (
  echo   Important on Xiaomi, Redmi and POCO: the phone closes apps to save battery.
  echo   Open the tip "Does it switch off by itself?" in the app and do what it says:
  echo   Autostart on, and Battery saver set to No restrictions.
  echo.
)
if "%MAKER%"=="realme" (
  echo   Important on realme, OPPO and OnePlus: the phone closes apps to save
  echo   battery. Open the tip "Does it switch off by itself?" in the app and do
  echo   what it says: Allow background activity, on.
  echo.
)
goto tidy_%MAKER%

:tidy_samsung
echo   When it works, switch USB debugging off and Auto Blocker on again.
goto stop

:tidy_xiaomi
echo   When it works, switch off again what you switched on in Developer options:
echo   USB debugging, Install via USB, and USB debugging (Security settings).
goto stop

:tidy_realme
echo   When it works, switch USB debugging off again, and "Disable permission
echo   monitoring" too if you switched it on.
goto stop

:tidy_motorola
:tidy_other
echo   When it works, switch USB debugging off again.

:stop
if exist "%SAYS%" del "%SAYS%" 2>nul
echo.
pause
