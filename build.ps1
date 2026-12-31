$ErrorActionPreference = "Stop"
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF"
$outExe = Join-Path $dir "DeskTodo.exe"

if (-not (Test-Path $csc)) {
    throw "Cannot find .NET Framework 4.8 compiler at $csc"
}

$manifest = Join-Path $dir "app.manifest"
$iconFile = Join-Path $dir "DeskTodo.ico"
$refCore = Join-Path $wpf "PresentationCore.dll"
$refFramework = Join-Path $wpf "PresentationFramework.dll"
$refBase = Join-Path $wpf "WindowsBase.dll"

$cscArgs = @(
    "/nologo"
    "/target:winexe"
    "/optimize+"
    "/platform:anycpu"
    "/win32manifest:$manifest"
    "/win32icon:$iconFile"
    "/out:$outExe"
    "/reference:System.dll"
    "/reference:System.Core.dll"
    "/reference:System.Drawing.dll"
    "/reference:System.Runtime.Serialization.dll"
    "/reference:System.Windows.Forms.dll"
    "/reference:System.Xaml.dll"
    "/reference:System.Xml.dll"
    "/reference:$refCore"
    "/reference:$refFramework"
    "/reference:$refBase"
    (Join-Path $dir "TaskStore.cs")
    (Join-Path $dir "DesktopHost.cs")
    (Join-Path $dir "MainWindow.cs")
    (Join-Path $dir "Program.cs")
)

& $csc @cscArgs

if ($LASTEXITCODE -ne 0) {
    throw "csc compilation failed with exit code $LASTEXITCODE"
}

$info = Get-Item $outExe
Write-Host ("Built {0} ({1:N1} KB)" -f $info.FullName, ($info.Length / 1KB))
