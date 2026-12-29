param([string]$BinaryPath = 'src/OpenSweep/obj/protected/OpenSweep.exe')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
$binary = (Resolve-Path -LiteralPath $BinaryPath).Path
$assembly = [Reflection.Assembly]::LoadFrom($binary)
[System.Windows.Application]::ResourceAssembly = $assembly
$app = New-Object OpenSweep.App
$app.InitializeComponent()
$window = New-Object OpenSweep.MainWindow
if (!$window.Title -or !$window.Content) { throw 'Window failed to initialize' }
Write-Output $window.Title
