# Run after building the unsigned Release application from the repository root.
param([string]$ToolDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('opensweep-obfuscar-' + [Guid]::NewGuid().ToString('N'))))
$ErrorActionPreference = 'Stop'
$env:DOTNET_ROLL_FORWARD = 'Major'

dotnet tool install Obfuscar.GlobalTool --version 2.2.48 --tool-path $ToolDirectory
if ($LASTEXITCODE) { throw 'Obfuscar installation failed' }

& (Join-Path $ToolDirectory 'obfuscar.console.exe') obfuscar.xml
if ($LASTEXITCODE) { throw 'Obfuscar failed' }
if (!(Select-String -Quiet -Path src/OpenSweep/obj/protected/Mapping.txt -Pattern 'OpenSweep.Core.* ->')) {
    throw 'No core symbols renamed'
}

python tools/bla-protect-windows.py src/OpenSweep/obj/protected/OpenSweep.exe src/OpenSweep/obj/bla/OpenSweep.exe src/OpenSweep/obj/bla/report.json
if ($LASTEXITCODE) { throw 'BLA staging failed' }

powershell.exe -NoProfile -STA -File tools/check-protected.ps1 -BinaryPath src/OpenSweep/obj/bla/OpenSweep.exe
if ($LASTEXITCODE) { throw 'Protected Windows startup failed' }
