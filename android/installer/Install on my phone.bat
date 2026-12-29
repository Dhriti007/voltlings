@echo off
setlocal EnableExtensions
title Voltlings for Android
cd /d "%~dp0"

set "APP=io.github.dhriti007.voltlings"
set "APK=voltlings-android.apk"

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
echo   Android platform-tools, about 8 MB. It goes into this folder and nowhere else.
echo.
choice /c YN /n /m "  Download it from Google now? (Y or N) "
if errorlevel 2 goto stop
echo.
curl.exe -L --fail --progress-bar -o platform-tools.zip https://dl.google.com/android/repository/platform-tools-latest-windows.zip
if errorlevel 1 (
  echo.
  echo   The download did not work. Check your internet connection and start this again.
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
set /a COUNT=0
"%ADB%" devices > "%TEMP%\voltlings-phones.txt" 2>nul
for /f "usebackq skip=1 tokens=1,2" %%A in ("%TEMP%\voltlings-phones.txt") do call :seen "%%A" "%%B"
del "%TEMP%\voltlings-phones.txt" 2>nul
if %COUNT% GTR 1 goto many
if defined PHONE goto install
if defined WAITING if not "%SAID%"=="waiting" (
  echo.
  echo   Your phone is asking "Allow USB debugging?". Tap Allow on the phone.
  set "SAID=waiting"
)
set /a TRY+=1
if %TRY% EQU 10 if not defined WAITING (
  echo.
  echo   No phone yet. Things to check:
  echo     - USB debugging is on. README.txt shows where.
  echo     - Samsung: Auto Blocker is off while you do this.
  echo     - The cable can carry data. Some cables only charge.
  echo   I keep looking. Close this window to stop.
)
if %TRY% GEQ 150 (
  echo.
  echo   Still no phone. If USB debugging is on and the cable is fine, Windows may need
  echo   Samsung's USB driver: https://developer.samsung.com/android-usb-driver
  goto stop
)
ping -n 3 127.0.0.1 >nul
goto look

:seen
if "%~2"=="device" (
  set "PHONE=%~1"
  set /a COUNT+=1
)
if "%~2"=="unauthorized" set "WAITING=yes"
exit /b

:many
echo.
echo   More than one phone is connected. Leave only one connected and start this again.
goto stop

rem ---------- the app ----------

:install
set "MODEL=your phone"
"%ADB%" -s "%PHONE%" shell getprop ro.product.model <nul > "%TEMP%\voltlings-model.txt" 2>nul
for /f "usebackq delims=" %%A in ("%TEMP%\voltlings-model.txt") do set "MODEL=%%A"
del "%TEMP%\voltlings-model.txt" 2>nul
echo.
echo   Found it: %MODEL%
echo   Installing Voltlings... If the phone asks to scan the app, that is fine.
"%ADB%" -s "%PHONE%" install -r "%APK%" <nul > "%TEMP%\voltlings-install.txt" 2>&1
findstr /b /c:"Success" "%TEMP%\voltlings-install.txt" >nul
if errorlevel 1 (
  echo.
  echo   The phone did not accept the app. It said:
  echo.
  type "%TEMP%\voltlings-install.txt"
  echo.
  echo   On a Samsung, check that Auto Blocker is off, then start this again.
  goto stop
)
echo   Installed.
echo.
echo   One more question. Android keeps the Accessibility switch grey for apps that
echo   do not come from the Play Store. I can unlock it for Voltlings only.
echo   You still switch it on yourself, on the phone.
echo.
choice /c YN /n /m "  Unlock the switch for Voltlings? (Y or N) "
if errorlevel 2 goto open
"%ADB%" -s "%PHONE%" shell appops set %APP% ACCESS_RESTRICTED_SETTINGS allow <nul >nul 2>nul

:open
"%ADB%" -s "%PHONE%" shell am start -n %APP%/.MainActivity <nul >nul 2>nul
echo.
echo   Done. Now look at your phone:
echo     1. Tap Open settings.
echo     2. Tap Installed apps, then Voltlings.
echo     3. Switch it on and tap Allow. Your hero is on the battery icon.
echo.
echo   When it works, switch USB debugging off and Auto Blocker on again.

:stop
echo.
pause
