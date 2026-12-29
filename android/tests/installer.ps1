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
    $p.StandardInput.Write($answers)
    $p.StandardInput.Close()
    if (-not $p.WaitForExit($seconds * 1000)) {
        & taskkill.exe /T /F /PID $p.Id 2>&1 | Out-Null
        Get-Process adb -ErrorAction SilentlyContinue | Stop-Process -Force
        $p.WaitForExit()
    }
    Start-Sleep -Milliseconds 300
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
Check 'it says what to check when no phone shows up' ($text -match 'No phone yet' -and $text -match 'Auto Blocker') $text
Check 'it has installed nothing' ($text -notmatch 'Installing') $text

# ---- 3. a phone that first asks for permission ----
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
        string log = Path.Combine(here, "calls.txt"), all = string.Join(" ", a);
        int asked = File.Exists(log) ? File.ReadAllLines(log).Count(l => l == "devices") : 0;
        File.AppendAllText(log, all + "\r\n");
        if (all == "devices") {
            Console.WriteLine("List of devices attached");
            if (asked >= 1) Console.WriteLine("R5CX1234567\t" + (asked < 3 ? "unauthorized" : "device"));
            if (File.Exists(Path.Combine(here, "two.txt"))) Console.WriteLine("emulator-5554\tdevice");
            Console.WriteLine();
        }
        if (all.Contains("getprop")) Console.WriteLine("SM-S931B");
        if (all.Contains(" install ")) {
            Console.WriteLine("Performing Streamed Install");
            if (File.Exists(Path.Combine(here, "refuse.txt"))) { Console.Error.WriteLine("adb.exe: failed to install voltlings-android.apk: Failure [INSTALL_FAILED_VERIFICATION_FAILURE]"); return 1; }
            Console.WriteLine("Success");
        }
        return 0;
    }
}
'@
$text = Run 'Y' 60
Write-Host $text
$did = Get-Content $calls
Check 'it tells the person to tap Allow on the phone' ($text -match 'Allow USB debugging') $text
Check 'it finds the phone and names it' ($text -match 'Found it: SM-S931B') $text
Check 'it installs the app on that phone' ($did -contains '-s R5CX1234567 install -r voltlings-android.apk') ($did -join ' | ')
Check 'it unlocks the switch after asking' ($text -match 'Unlock the switch' -and $did -contains '-s R5CX1234567 shell appops set io.github.dhriti007.voltlings ACCESS_RESTRICTED_SETTINGS allow') ($did -join ' | ')
Check 'it opens the app' ($did -contains '-s R5CX1234567 shell am start -n io.github.dhriti007.voltlings/.MainActivity') ($did -join ' | ')
Check 'it says what to do next' ($text -match 'Tap Installed apps, then Voltlings') $text
Check 'it does nothing else on the phone' (($did | Where-Object { $_ -match ' shell ' -and $_ -notmatch 'getprop|appops set io.github|am start -n io.github' }).Count -eq 0) ($did -join ' | ')

# ---- 4. the person does not want the switch unlocked ----
Remove-Item $calls
$text = Run 'N' 60
$did = Get-Content $calls
Check 'no: the switch stays as it is, the app opens' (-not ($did -match 'appops') -and ($did -match 'am start')) ($did -join ' | ')

# ---- 5. the phone refuses ----
Remove-Item $calls; Set-Content (Join-Path $here 'refuse.txt') 'x'
$text = Run 'Y' 60
Write-Host $text
$did = Get-Content $calls
Check 'a refusal is shown and nothing more happens' ($text -match 'did not accept the app' -and $text -match 'INSTALL_FAILED_VERIFICATION_FAILURE' -and -not ($did -match 'appops|am start')) $text
Remove-Item (Join-Path $here 'refuse.txt')

# ---- 6. two phones ----
Remove-Item $calls; Set-Content (Join-Path $here 'two.txt') 'x'
Add-Content $calls "devices`r`ndevices`r`ndevices"
$text = Run 'Y' 60
Check 'two phones: it asks for one' ($text -match 'More than one phone' -and -not ((Get-Content $calls) -match 'install')) $text

Write-Host "`n$(if ($failures) { "$failures failed" } else { 'all passed' })"
exit $failures
