# Tries "Install on my phone.bat" on Windows, with a stand-in for the phone: a small program
# that answers like Google's adb and writes down what it was asked.
$ErrorActionPreference = 'Stop'
$failures = 0
function Check($name, $ok, $got) {
    if ($ok) { Write-Host "PASS  $name" } else { Write-Host "FAIL  $name`n        got: $got"; $script:failures++ }
}

# A folder with spaces and brackets in its name, as people have them.
$here = Join-Path $env:RUNNER_TEMP 'My Stuff (new)\Voltlings for Android'
New-Item -ItemType Directory -Force $here | Out-Null
Copy-Item 'android\installer\Install on my phone.bat' $here
Set-Content (Join-Path $here 'voltlings-android.apk') 'stand-in'

function Run($answers, $seconds) {
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = "$env:SystemRoot\System32\cmd.exe"
    $info.Arguments = '/d /c ""' + (Join-Path $here 'Install on my phone.bat') + '""'
    $info.WorkingDirectory = $env:SystemRoot
    $info.UseShellExecute = $false
    $info.RedirectStandardInput = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    # only Windows' own programs, so that an adb of this machine is not found
    $info.EnvironmentVariables['PATH'] = "$env:SystemRoot\System32;$env:SystemRoot"
    $info.EnvironmentVariables['LOCALAPPDATA'] = $env:RUNNER_TEMP
    $p = [System.Diagnostics.Process]::Start($info)
    $out = $p.StandardOutput.ReadToEndAsync()
    $err = $p.StandardError.ReadToEndAsync()
    $p.StandardInput.Write($answers)
    $p.StandardInput.Close()
    if (-not $p.WaitForExit($seconds * 1000)) {
        & taskkill.exe /T /F /PID $p.Id 2>&1 | Out-Null
        Get-Process adb -ErrorAction SilentlyContinue | Stop-Process -Force
        $p.WaitForExit()
    }
    Start-Sleep -Milliseconds 300
    $script:complaints = $err.Result
    return $out.Result
}

# ---- 1. no adb, and the person says no ----
$text = Run 'N' 30
Write-Host $text
Check 'asks before it downloads anything' ($text -match 'Download it from Google now') $text
Check 'no means no' (-not (Test-Path (Join-Path $here 'platform-tools'))) ''

# ---- 2. the person says yes: the real download, and no phone ----
$text = Run 'Y' 75
Write-Host $text
$adb = Join-Path $here 'platform-tools\adb.exe'
Check 'the tool from Google is there' (Test-Path $adb) $text
Check 'it is signed by Google' ((Get-AuthenticodeSignature $adb).Status -eq 'Valid' -and (Get-AuthenticodeSignature $adb).SignerCertificate.Subject -match 'Google') (Get-AuthenticodeSignature $adb | Out-String)
Check 'the zip is gone' (-not (Test-Path (Join-Path $here 'platform-tools.zip'))) ''
Check 'it says what to check when no phone shows up' ($text -match 'No phone yet' -and $text -match 'Auto Blocker' -and $text -match 'File transfer') $text
Check 'it has installed nothing' ($text -notmatch 'Installing') $text

# ---- the stand-in for the phone ----
# Files beside the installer say what kind of phone it is and how it behaves:
#   phone.txt    maker, brand, model and Android's number, one per line (without it: a Samsung with Android 15)
#   refuse.txt   what the phone answers to "install" instead of Success; "once:" in front: only the first time
#   locked.txt   the phone does not unlock the switch
#   pruned.txt   the phone answers the way Android 13 and 14 do when the switch was never locked
#   two.txt      a second phone is connected
#   serial.txt   the phone's own name for itself, in place of R5CX1234567
Get-Process adb -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 1
Remove-Item -Recurse -Force (Join-Path $here 'platform-tools')
New-Item -ItemType Directory (Join-Path $here 'platform-tools') | Out-Null
$calls = Join-Path $here 'calls.txt'
Add-Type -OutputType ConsoleApplication -OutputAssembly $adb -TypeDefinition @'
using System; using System.IO; using System.Linq;
class Adb {
    static int Main(string[] a) {
        string here = Path.GetDirectoryName(Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location));
        Func<string, string> at = name => Path.Combine(here, name);
        string log = at("calls.txt"), all = string.Join(" ", a);
        string[] before = File.Exists(log) ? File.ReadAllLines(log) : new string[0];
        int asked = before.Count(l => l == "devices"), installs = before.Count(l => l.Contains(" install "));
        File.AppendAllText(log, all + "\r\n");
        string[] phone = File.Exists(at("phone.txt")) ? File.ReadAllLines(at("phone.txt")) : new[] { "samsung", "samsung", "SM-S931B", "35" };
        if (all == "devices") {
            Console.WriteLine("List of devices attached");
            string serial = File.Exists(at("serial.txt")) ? File.ReadAllText(at("serial.txt")).Trim() : "R5CX1234567";
            if (asked >= 1) Console.WriteLine(serial + "\t" + (asked < 3 ? "unauthorized" : "device"));
            if (File.Exists(at("two.txt"))) Console.WriteLine("emulator-5554\tdevice");
            Console.WriteLine();
        }
        if (all.Contains("getprop ro.product.manufacturer")) { Console.WriteLine(phone[0]); Console.WriteLine(phone[1]); }
        else if (all.Contains("getprop ro.product.model")) Console.WriteLine(phone[2]);
        else if (all.Contains("getprop ro.build.version.sdk")) Console.WriteLine(phone[3]);
        if (all.Contains(" install ")) {
            Console.WriteLine("Performing Streamed Install");
            string refuse = File.Exists(at("refuse.txt")) ? File.ReadAllText(at("refuse.txt")).Trim() : "";
            if (refuse.StartsWith("once:")) refuse = installs == 0 ? refuse.Substring(5) : "";
            if (refuse != "") { Console.Error.WriteLine("adb.exe: failed to install voltlings-android.apk: " + refuse); return 1; }
            Console.WriteLine("Success");
        }
        if (all.Contains(" uninstall ")) Console.WriteLine("Success");
        if (all.Contains("appops get")) {
            if (File.Exists(at("locked.txt"))) Console.WriteLine("ACCESS_RESTRICTED_SETTINGS: deny");
            else if (File.Exists(at("pruned.txt"))) { Console.WriteLine("No operations."); Console.WriteLine("Default mode: allow"); }
            else Console.WriteLine("ACCESS_RESTRICTED_SETTINGS: allow; time=+1m2s301ms ago");
        }
        return 0;
    }
}
'@

function Phone($maker, $brand, $model, $sdk) { Set-Content (Join-Path $here 'phone.txt') @($maker, $brand, $model, $sdk) }
function Fresh {
    foreach ($f in 'calls.txt', 'refuse.txt', 'locked.txt', 'pruned.txt', 'two.txt', 'phone.txt', 'serial.txt') { Remove-Item (Join-Path $here $f) -ErrorAction SilentlyContinue }
    # the phone is already allowed: three earlier questions
    Add-Content $calls "devices`r`ndevices`r`ndevices"
}
$app = 'io.github.dhriti007.voltlings'
# all that the installer may ask of the phone
$allowed = 'getprop ro\.|appops set ' + $app + ' ACCESS_RESTRICTED_SETTINGS allow$|appops get ' + $app + ' ACCESS_RESTRICTED_SETTINGS$|am start -n ' + $app + '/\.MainActivity$'
$onPhone = { param($did) ($did | Where-Object { $_ -match ' shell ' -and $_ -notmatch $allowed }) }

# ---- 3. a Samsung that first asks for permission ----
$text = Run 'Y' 60
Write-Host $text
$did = Get-Content $calls
Check 'it tells the person to tap Allow on the phone' ($text -match 'Allow USB debugging') $text
Check 'it finds the phone and names it' ($text -match 'Found it: SM-S931B') $text
Check 'it installs the app on that phone' ($did -contains '-s R5CX1234567 install -r voltlings-android.apk') ($did -join ' | ')
Check 'it unlocks the switch after asking' ($text -match 'Unlock the switch' -and $did -contains "-s R5CX1234567 shell appops set $app ACCESS_RESTRICTED_SETTINGS allow") ($did -join ' | ')
Check 'it makes sure that this worked' ($text -match 'Unlocked\.' -and $text -notmatch 'did not tell me') $text
Check 'it opens the app' ($did -contains "-s R5CX1234567 shell am start -n $app/.MainActivity") ($did -join ' | ')
Check 'Samsung: it says what to do next' ($text -match 'Tap Installed apps, then Voltlings' -and $text -match 'Auto Blocker on again') $text
Check 'it does nothing else on the phone' ((& $onPhone $did).Count -eq 0 -and -not ($did -match 'uninstall')) ($did -join ' | ')
Check 'Windows has no complaints' ($complaints.Trim() -eq '') $complaints
Check 'it tidies up after itself' (-not (Test-Path (Join-Path $env:TEMP 'voltlings-phone-says.txt'))) ''

# ---- 4. the person does not want the switch unlocked ----
Fresh
$text = Run 'N' 60
$did = Get-Content $calls
Check 'no: the switch stays as it is, the app opens' (-not ($did -match 'appops') -and ($did -match 'am start') -and $text -notmatch 'did not tell me') ($did -join ' | ')

# ---- 5. the phone refuses ----
Fresh; Set-Content (Join-Path $here 'refuse.txt') 'Failure [INSTALL_FAILED_VERIFICATION_FAILURE]'
$text = Run 'Y' 60
Write-Host $text
$did = Get-Content $calls
Check 'a refusal is shown and nothing more happens' ($text -match 'did not accept the app' -and $text -match 'INSTALL_FAILED_VERIFICATION_FAILURE' -and -not ($did -match 'appops|am start')) $text
Check 'Samsung: it points to Auto Blocker and to the safety check' ($text -match 'Auto Blocker is off' -and $text -match 'Play Protect') $text

# ---- 6. two phones ----
Fresh; Set-Content (Join-Path $here 'two.txt') 'x'
$text = Run 'Y' 60
Check 'two phones: it asks for one' ($text -match 'More than one phone' -and -not ((Get-Content $calls) -match 'install')) $text

# ---- 7. a Redmi without "Install via USB" ----
Fresh; Phone 'Xiaomi' 'Redmi' '23053RN02A' '34'
Set-Content (Join-Path $here 'refuse.txt') 'Failure [INSTALL_FAILED_USER_RESTRICTED: Install canceled by user]'
$text = Run 'Y' 60
Write-Host $text
$did = Get-Content $calls
Check 'Redmi: it warns about the question on the phone before it installs' ($text -match '(?s)tap Install\..*Installing Voltlings') $text
Check 'Redmi: a refusal is explained with the switch that is missing' ($text -match 'Install via USB' -and $text -match 'SIM card' -and $text -match 'Xiaomi account' -and -not ($did -match 'appops|am start')) $text

# ---- 8. a POCO where all is well, and one that does not unlock the switch ----
Fresh; Phone 'Xiaomi' 'POCO' '2311DRK48I' '35'
$text = Run 'Y' 60
Write-Host $text
Check 'POCO: its own steps' ($text -match 'Tap Downloaded apps, then Voltlings' -and $text -match 'wait 10 seconds' -and $text -notmatch 'Installed apps') $text
Check 'POCO: it says how to keep the app alive' ($text -match 'Autostart on' -and $text -match 'No restrictions') $text
Check 'POCO: it says what to switch off again' ($text -match 'Install via USB, and USB debugging \(Security settings\)') $text
Fresh; Phone 'Xiaomi' 'POCO' '2311DRK48I' '35'; Set-Content (Join-Path $here 'locked.txt') 'x'
$text = Run 'Y' 60
Check 'POCO: a switch that stays locked is noticed and explained' ($text -match 'did not tell me' -and $text -match 'Is the switch grey' -and $text -match 'Or switch on "USB debugging \(Security settings\)"' -and $text -cnotmatch 'Unlocked\.') $text

# ---- 9. a realme ----
Fresh; Phone 'realme' 'realme' 'RMX3301' '35'
$text = Run 'Y' 60
Write-Host $text
Check 'realme: its own steps' ($text -match 'Tap Voltlings\. It is under Downloaded apps' -and $text -match 'Allow background activity' -and $text -match 'monitoring" too if you switched it on') $text
Fresh; Phone 'realme' 'realme' 'RMX3301' '35'; Set-Content (Join-Path $here 'refuse.txt') 'Failure [INSTALL_FAILED_USER_RESTRICTED: Install canceled by user]'
$text = Run 'Y' 60
Check 'realme: a refusal is explained' ($text -match 'tap Install' -and $text -match 'Disable permission monitoring' -and $text -notmatch 'SIM card') $text

# ---- 10. a Motorola with Android 12, which has no grey switch ----
Fresh; Phone 'motorola' 'motorola' 'moto g(60)' '31'
$text = Run '' 60
Write-Host $text
$did = Get-Content $calls
Check 'Motorola: a name with brackets is shown as it is' ($text -match 'Found it: moto g\(60\)') $text
Check 'Android 12: no question about the switch, and nothing is changed' ($text -notmatch 'Unlock the switch' -and -not ($did -match 'appops') -and ($did -match 'am start')) ($did -join ' | ')
Check 'Motorola: its own steps' ($text -match 'Tap Voltlings\. It is under Downloaded apps' -and $text -match 'switch USB debugging off again\.' -and $text -notmatch 'Auto Blocker|Autostart|background activity') $text

# ---- 11. Android 13 and 14 answer in another way when the switch was never locked ----
Fresh; Phone 'motorola' 'motorola' 'moto g54 5G' '34'; Set-Content (Join-Path $here 'pruned.txt') 'x'
$text = Run 'Y' 60
Check 'Android 14: the other answer counts as unlocked too' ($text -match 'Unlocked\.' -and $text -notmatch 'did not tell me') $text

# ---- 12. a phone whose name tries to give Windows an order ----
Fresh; Phone 'Nobody' 'nobody' 'X1 & echo gotcha> gotcha.txt & rem' '35'
$text = Run 'Y' 60
Write-Host $text
Check 'a name is only ever shown, never obeyed' ($text -match 'Found it: X1 & echo gotcha> gotcha\.txt & rem' -and -not (Test-Path (Join-Path $here 'gotcha.txt')) -and -not (Test-Path (Join-Path $env:SystemRoot 'gotcha.txt')) -and $text -match 'Installed\.') $text
Check 'an unknown maker gets the plain steps' ($text -match 'Tap Voltlings\. It is under Downloaded apps' -and $text -match 'switch USB debugging off again\.') $text

Fresh; Phone 'samsung' 'samsung' 'SM-S931B' '35,APK=7'
$text = Run 'Y' 60
Check 'an answer that is no number is not used as one' ((Get-Content $calls) -contains '-s R5CX1234567 install -r voltlings-android.apk' -and $text -match 'Installed\.') $text
Fresh; Set-Content (Join-Path $here 'serial.txt') 'x"&cd.>gotcha.txt&"'
$text = Run 'Y' 60
Write-Host $text
$did = Get-Content $calls
Check 'a phone with an odd name for itself is left alone' ($text -match 'no phone should have' -and -not (Test-Path (Join-Path $here 'gotcha.txt')) -and -not ($did -match 'install|shell')) ($did -join ' | ')
Fresh; Set-Content (Join-Path $here 'serial.txt') '192.168.1.20:5555'
$text = Run 'Y' 60
Check 'a phone on the network is fine' ((Get-Content $calls) -contains '-s 192.168.1.20:5555 install -r voltlings-android.apk') $text

# ---- 13. another Voltlings is on the phone already ----
$other = "once:Failure [INSTALL_FAILED_UPDATE_INCOMPATIBLE: Existing package $app signatures do not match newer version; ignoring!]"
Fresh; Set-Content (Join-Path $here 'refuse.txt') $other
$text = Run 'N' 60
$did = Get-Content $calls
Check 'another Voltlings: nothing is taken off without a yes' ($text -match 'Take the old Voltlings off' -and -not ($did -match 'uninstall|am start')) ($did -join ' | ')
Fresh; Set-Content (Join-Path $here 'refuse.txt') $other
$text = Run 'YY' 60
Write-Host $text
$did = Get-Content $calls
Check 'with a yes it takes the old one off and installs again' (($did -contains "-s R5CX1234567 uninstall $app") -and ($did -match ' install ').Count -eq 2 -and $text -match 'Installed\.' -and ($did -match 'am start')) ($did -join ' | ')

# ---- 14. a newer Voltlings is on the phone, a full phone, an old phone ----
Fresh; Set-Content (Join-Path $here 'refuse.txt') 'Failure [INSTALL_FAILED_VERSION_DOWNGRADE: Downgrade detected: Update version code 601 is older than current 700]'
$text = Run 'Y' 60
$did = Get-Content $calls
Check 'a newer Voltlings stays, and the app opens' ($text -match 'newer Voltlings is already on the phone' -and -not ($did -match 'uninstall') -and ($did -match 'am start')) $text
Fresh; Set-Content (Join-Path $here 'refuse.txt') 'Failure [INSTALL_FAILED_INSUFFICIENT_STORAGE]'
$text = Run 'Y' 60
Check 'a full phone is called a full phone' ($text -match 'The phone is full' -and -not ((Get-Content $calls) -match 'am start')) $text
Fresh; Phone 'samsung' 'samsung' 'SM-J320F' '22'
$text = Run 'Y' 60
Check 'an old phone is told so before anything is tried' ($text -match 'too old' -and -not ((Get-Content $calls) -match ' install ')) $text

# ---- the notes that go with it ----
foreach ($file in 'README.txt', 'Install on my phone.bat') {
    $bytes = [System.IO.File]::ReadAllBytes((Resolve-Path "android\installer\$file"))
    Check "$file is plain text that every Windows shows right" (($bytes | Where-Object { $_ -gt 126 -or ($_ -lt 32 -and $_ -ne 10 -and $_ -ne 13) }).Count -eq 0) ''
}
$notes = Get-Content 'android\installer\README.txt' -Raw
Check 'the notes have the steps for each maker' (($notes -cmatch 'SAMSUNG') -and ($notes -cmatch 'XIAOMI, REDMI, POCO') -and ($notes -cmatch 'REALME') -and ($notes -cmatch 'MOTOROLA') -and ($notes -cmatch 'Install via USB') -and ($notes -cmatch 'Autostart')) ''

Write-Host "`n$(if ($failures) { "$failures failed" } else { 'all passed' })"
exit $failures
