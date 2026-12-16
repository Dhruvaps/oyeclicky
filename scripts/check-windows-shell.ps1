param([Parameter(Mandatory)][string]$Application)
$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Run this test only in a disposable Windows CI profile.' }
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class OyeShellProbe {
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window,uint message,IntPtr w,IntPtr l);
}
'@
$program=(Resolve-Path -LiteralPath $Application).Path
$runKey='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$command='"'+$program+'" --startup'
if ((Get-ItemProperty -LiteralPath $runKey -Name OyeClicky -ErrorAction SilentlyContinue).OyeClicky) {
    throw 'Test profile already has an OyeClicky startup entry.'
}
$process=Start-Process -FilePath $program -WorkingDirectory (Split-Path -Parent $program) -PassThru

function Wait-OyeCondition($Condition,[string]$Failure) {
    for($i=0;$i -lt 45;$i++) {
        if (& $Condition) { return }
        Start-Sleep -Milliseconds 200
    }
    throw $Failure
}

function Find-OyeControl($Root,[string]$Name) {
    $byName=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$Name)
    $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$byName)
}

try {
    Wait-OyeCondition {$process.Refresh(); $process.MainWindowHandle -ne [IntPtr]::Zero} 'Companion window did not open'
    $window=$process.MainWindowHandle
    $root=[System.Windows.Automation.AutomationElement]::FromHandle($window)
    $advanced=Find-OyeControl $root 'Advanced diagnostics'
    if (!$advanced) { throw 'Advanced diagnostics not found' }
    $advanced.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    $startup=Find-OyeControl $root 'Open OyeClicky when I sign in to Windows'
    if (!$startup) { throw 'Startup checkbox not found' }
    $toggle=$startup.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    $toggle.Toggle()
    Wait-OyeCondition { (Get-ItemProperty -LiteralPath $runKey).OyeClicky -ceq $command } 'Startup command was not registered'
    $toggle.Toggle()
    Wait-OyeCondition { !(Get-ItemProperty -LiteralPath $runKey -Name OyeClicky -ErrorAction SilentlyContinue).OyeClicky } 'Startup command was not removed'
    Write-Host '::notice::Verified per-user startup registration and removal'

    $hide=Find-OyeControl $root 'Hide to system tray'
    if(!$hide) { throw 'Tray control not found' }
    $hide.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Wait-OyeCondition { ![OyeShellProbe]::IsWindowVisible($window) -and !$process.HasExited } 'Tray hide did not preserve the process'
    if(![OyeShellProbe]::PostMessage($window,0x801b,[IntPtr]::Zero,[IntPtr]0x401)) { throw 'Could not deliver tray restore event' }
    Wait-OyeCondition { [OyeShellProbe]::IsWindowVisible($window) } 'Tray selection did not restore the window'
    Write-Host '::notice::Verified tray hide and restoration through the shell callback'
} finally {
    if ((Get-ItemProperty -LiteralPath $runKey -Name OyeClicky -ErrorAction SilentlyContinue).OyeClicky -ceq $command) {
        Remove-ItemProperty -LiteralPath $runKey -Name OyeClicky
    }
    if (!$process.HasExited) {
        $null=$process.CloseMainWindow()
        if(!$process.WaitForExit(5000)) { $process.Kill() }
    }
}
