# Executar dentro do Windows Sandbox, com o pacote (TestHost compilado) mapeado em C:\IisDark.
# Em build 26100 com AppsUseLightTheme=1, o modo "file" falha de proposito no assert de luma:
# o conteudo DirectUI do OpenFileDialog segue o tema claro do sistema (limitacao conhecida).
$ErrorActionPreference = 'Continue'
$root = 'C:\IisDark'
$reports = Join-Path $root 'sandbox-reports'
$logs = Join-Path $root 'sandbox-logs'
if (Test-Path $reports) { Remove-Item $reports -Recurse -Force }
if (Test-Path $logs) { Remove-Item $logs -Recurse -Force }
New-Item -ItemType Directory -Path $reports -Force | Out-Null
New-Item -ItemType Directory -Path $logs -Force | Out-Null
$resultsPath = Join-Path $reports 'sandbox-results.txt'
$script:failures = 0
$resultLines = New-Object System.Collections.Generic.List[string]

function Add-Failure([string]$mode, [string]$message) {
    $script:failures++
    $resultLines.Add("failure mode=$mode message=$message")
}

function Add-Report([string]$line) {
    $resultLines.Add($line)
}

function Read-Report([string]$path) {
    $values = @{}
    if (-not (Test-Path -LiteralPath $path)) { return $values }
    foreach ($line in Get-Content -LiteralPath $path -ErrorAction SilentlyContinue) {
        $index = $line.IndexOf('=')
        if ($index -le 0) { continue }
        $values[$line.Substring(0, $index)] = $line.Substring($index + 1)
    }
    return $values
}

function Expect-Equal([string]$mode, $report, [string]$key, [string]$expected) {
    if (-not $report.ContainsKey($key)) { Add-Failure $mode "missing field $key"; return }
    if ($report[$key] -ne $expected) { Add-Failure $mode "$key='$($report[$key])' expected='$expected'" }
}

function Expect-True([string]$mode, $report, [string]$key) {
    Expect-Equal $mode $report $key 'True'
}

function Expect-DoubleBelow([string]$mode, $report, [string]$key, [double]$limit) {
    if (-not $report.ContainsKey($key)) { Add-Failure $mode "missing field $key"; return }
    $value = 0.0
    if (-not [double]::TryParse($report[$key], [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$value)) {
        Add-Failure $mode "$key is not numeric"; return
    }
    if ($value -ge $limit) { Add-Failure $mode "$key=$value not below $limit" }
}

function Expect-IntAtLeast([string]$mode, $report, [string]$key, [int]$minimum) {
    if (-not $report.ContainsKey($key)) { Add-Failure $mode "missing field $key"; return }
    $value = 0
    if (-not [int]::TryParse($report[$key], [ref]$value)) { Add-Failure $mode "$key is not integer"; return }
    if ($value -lt $minimum) { Add-Failure $mode "$key=$value below $minimum" }
}

function Expect-DeltaBelow([string]$mode, $report, [string]$beforeKey, [string]$afterKey, [int]$limit) {
    if (-not $report.ContainsKey($beforeKey) -or -not $report.ContainsKey($afterKey)) { Add-Failure $mode "missing delta fields"; return }
    $before = 0; $after = 0
    if (-not [int]::TryParse($report[$beforeKey], [ref]$before) -or -not [int]::TryParse($report[$afterKey], [ref]$after)) { Add-Failure $mode 'delta fields not numeric'; return }
    if (($after - $before) -gt $limit) { Add-Failure $mode "$beforeKey->$afterKey delta=$($after-$before) above $limit" }
}

function Test-Mode([string]$name, $report) {
    if ($report.Count -eq 0) { Add-Failure $name 'report missing or empty'; return }
    foreach ($key in @($report.Keys)) {
        if ($key -match 'Error$') {
            $value = [string]$report[$key]
            if ($value.Length -gt 0 -and $value -ne '0' -and $value -ne 'False') {
                Add-Failure $name "$key='$value'"
            }
        }
    }
    switch ($name) {
        'complex' {
            Expect-True $name $report 'complexTestReady'
            Expect-True $name $report 'complexTestMainClosed'
            Expect-True $name $report 'complexTestShutdown'
            Expect-DoubleBelow $name $report 'complexTestScreenshotBrightFraction' 0.08
            Expect-DoubleBelow $name $report 'complexTestScreenshotMeanLuma' 70
            Expect-IntAtLeast $name $report 'complexTestCheckedCheckAccentPixels' 20
            Expect-IntAtLeast $name $report 'complexTestCheckedRadioAccentPixels' 20
            Expect-IntAtLeast $name $report 'complexTestGroupBoxCaptionBrightPixels' 20
            Expect-IntAtLeast $name $report 'complexTestGroupHeaderLinePixels' 30
        }
        'stability' {
            Expect-True $name $report 'stabilityTestReady'
            Expect-True $name $report 'stabilityTestShutdown'
            Expect-Equal $name $report 'stabilityTestThreadErrorCount' '0'
            Expect-Equal $name $report 'stabilityTestFormsCreated' $report['stabilityTestFormsClosed']
            Expect-IntAtLeast $name $report 'stabilityTestFormsCreated' 29
            Expect-Equal $name $report 'stabilityTestModalForms' '3'
            Expect-Equal $name $report 'stabilityTestThreadsCompleted' '4'
            Expect-DeltaBelow $name $report 'stabilityTestHandlesBefore' 'stabilityTestHandlesAfter' 80
            Expect-DeltaBelow $name $report 'stabilityTestGdiBefore' 'stabilityTestGdiAfter' 10
            Expect-DeltaBelow $name $report 'stabilityTestUserBefore' 'stabilityTestUserAfter' 20
        }
        'messagebox' {
            Expect-True $name $report 'messageBoxTestReady'
            Expect-True $name $report 'messageBoxTestFound'
            Expect-True $name $report 'messageBoxTestCaptured'
            Expect-True $name $report 'messageBoxTestButtonClicked'
            Expect-Equal $name $report 'messageBoxTestResult' 'OK'
            Expect-DoubleBelow $name $report 'messageBoxTestBrightFraction' 0.05
            Expect-DoubleBelow $name $report 'messageBoxTestMeanLuma' 70
        }
        'common' {
            Expect-True $name $report 'commonDialogTestReady'
            Expect-True $name $report 'commonDialogTestFound'
            Expect-True $name $report 'commonDialogTestCaptured'
            Expect-True $name $report 'commonDialogTestShutdown'
            Expect-Equal $name $report 'commonDialogTestClass' '#32770'
            Expect-Equal $name $report 'commonDialogTestResult' 'Cancel'
            Expect-DoubleBelow $name $report 'commonDialogTestMeanLuma' 120
        }
        'font' {
            Expect-True $name $report 'commonDialogTestFound'
            Expect-True $name $report 'commonDialogTestCaptured'
            Expect-True $name $report 'commonDialogTestShutdown'
            Expect-Equal $name $report 'commonDialogTestClass' '#32770'
            Expect-Equal $name $report 'commonDialogTestResult' 'Cancel'
            Expect-DoubleBelow $name $report 'commonDialogTestMeanLuma' 120
        }
        'file' {
            Expect-True $name $report 'commonDialogTestFound'
            Expect-True $name $report 'commonDialogTestCaptured'
            Expect-True $name $report 'commonDialogTestShutdown'
            Expect-Equal $name $report 'commonDialogTestClass' '#32770'
            Expect-Equal $name $report 'commonDialogTestResult' 'Cancel'
            Expect-DoubleBelow $name $report 'commonDialogTestMeanLuma' 70
        }
        'theme-engine' {
            Expect-True $name $report 'themeEngineTestReady'
            Expect-True $name $report 'themeEngineTestMainClosed'
            Expect-True $name $report 'themeEngineTestShutdown'
            Expect-True $name $report 'themeEngineTestLateTextFocused'
        }
        'visual' {
            Expect-True $name $report 'visualTestReady'
            Expect-True $name $report 'visualTestDialogShown'
            Expect-True $name $report 'visualTestDialogClosed'
            Expect-True $name $report 'visualTestMainClosed'
            Expect-True $name $report 'visualTestShutdown'
        }
        'lifecycle' {
            Expect-True $name $report 'lifecycleTestReady'
            Expect-True $name $report 'lifecycleTestShutdown'
            Expect-True $name $report 'lifecycleTestSecondShutdown'
            Expect-True $name $report 'lifecycleTestExternalHookInstalled'
            Expect-True $name $report 'lifecycleTestExternalHookRemoved'
            Expect-Equal $name $report 'lifecycleTestExternalHookError' '0'
        }
    }
}

function Run-Mode([string]$name, [string[]]$arguments, [string]$bridge, [string]$trigger) {
    $reportPath = Join-Path $reports ($name + '.txt')
    $screenPath = Join-Path $reports ($name + '.png')
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = Join-Path $root 'IisDark.TestHost.exe'
    $psi.Arguments = ($arguments -join ' ')
    $psi.WorkingDirectory = $root
    $psi.UseShellExecute = $false
    $psi.RedirectStandardError = $true
    $psi.RedirectStandardOutput = $true
    $psi.EnvironmentVariables['IISDARK_TEST_MODE'] = '1'
    $psi.EnvironmentVariables['IISDARK_TEST_LOG_DIR'] = $logs
    $psi.EnvironmentVariables['IISDARK_RUN_ID'] = [Guid]::NewGuid().ToString('N')
    $psi.EnvironmentVariables['IISDARK_TESTHOST_REPORT'] = $reportPath
    $psi.EnvironmentVariables['IISDARK_TESTHOST_SCREENSHOT'] = $screenPath
    $psi.EnvironmentVariables['IISDARK_TESTHOST_MESSAGEBOX_SCREENSHOT'] = $screenPath
    $psi.EnvironmentVariables['IISDARK_TESTHOST_COMMONDIALOG_SCREENSHOT'] = $screenPath
    $psi.EnvironmentVariables['APPDOMAIN_MANAGER_ASM'] = $script:asmName
    $psi.EnvironmentVariables['APPDOMAIN_MANAGER_TYPE'] = 'IisDark.Hook.IisDarkDomainManager'
    if ([string]::IsNullOrEmpty($bridge)) {
        $psi.EnvironmentVariables.Remove('IISDARK_CONTROL_BRIDGE')
    }
    else {
        $psi.EnvironmentVariables['IISDARK_CONTROL_BRIDGE'] = $bridge
    }
    if ([string]::IsNullOrEmpty($trigger)) {
        $psi.EnvironmentVariables.Remove('IISDARK_VISUAL_TRIGGER')
    }
    else {
        $psi.EnvironmentVariables['IISDARK_VISUAL_TRIGGER'] = $trigger
    }

    $process = [System.Diagnostics.Process]::Start($psi)
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $exited = $process.WaitForExit(60000)
    if (-not $exited) {
        try { $process.Kill() } catch { }
        Add-Failure $name 'timeout after 60s'
    }
    $process.WaitForExit()
    $exitCode = $process.ExitCode
    $stderr = $stderrTask.Result
    $stdout = $stdoutTask.Result
    if ($exitCode -ne 0) { Add-Failure $name "exitCode=$exitCode" }
    if ($stderr.Length -gt 0) { Add-Failure $name ("stderr=" + ($stderr -replace '\r?\n', ' ')) }
    $report = Read-Report $reportPath
    Test-Mode $name $report
    Add-Report ("mode={0} exitCode={1} report={2} reportFields={3}" -f $name, $exitCode, (Test-Path -LiteralPath $reportPath), $report.Count)
}

try {
    Add-Report ("sandboxUser=" + $env:USERNAME)
    Add-Report ("sandboxComputer=" + $env:COMPUTERNAME)
    Add-Report ("sandboxOs=" + [Environment]::OSVersion.VersionString)
    Add-Report ("sandboxClr=" + [Environment]::Version)
    Add-Report ("inetmgrPresent=" + (Test-Path 'C:\Windows\System32\inetsrv\InetMgr.exe'))
    Add-Report ("testhostPresent=" + (Test-Path (Join-Path $root 'IisDark.TestHost.exe')))
    Add-Report ("hookPresent=" + (Test-Path (Join-Path $root 'IisDark.Hook.dll')))
    Add-Report ("startedAt=" + (Get-Date).ToString('o'))

    $script:asmName = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $root 'IisDark.Hook.dll')).FullName
    Add-Report ("asm=" + $script:asmName)

    Run-Mode 'complex' @('--complex-controls-test') 'visual' 'combined'
    Run-Mode 'stability' @('--stability-stress-test') 'visual' 'combined'
    Run-Mode 'messagebox' @('--messagebox-test') '' ''
    Run-Mode 'common' @('--common-dialog-test') '' ''
    Run-Mode 'font' @('--font-dialog-test') '' ''
    Run-Mode 'file' @('--file-dialog-test') '' ''
    Run-Mode 'theme-engine' @('--theme-engine-test') 'visual' 'combined'
    Run-Mode 'visual' @('--visual-test') 'visual' 'combined'
    Run-Mode 'lifecycle' @('--lifecycle-test') 'visual' 'combined'
}
catch {
    Add-Failure 'harness' (($_.Exception.ToString()) -replace '\r?\n', ' ')
}

Add-Report ("summary failures=" + $script:failures)
Add-Report ("finishedAt=" + (Get-Date).ToString('o'))
Set-Content -LiteralPath $resultsPath -Value $resultLines -Encoding UTF8
Set-Content -LiteralPath (Join-Path $reports 'sandbox-done.txt') -Value 'done' -Encoding UTF8
Start-Sleep -Seconds 2
Start-Process -FilePath 'shutdown.exe' -ArgumentList '/s','/t','10' -WindowStyle Hidden | Out-Null
