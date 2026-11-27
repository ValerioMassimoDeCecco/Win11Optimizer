$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (!(Test-Path $csc)) {
    throw "csc.exe non trovato in $csc"
}

$outExe = Join-Path $root 'Win11Optimizer.exe'
$outCfg = Join-Path $root 'Win11Optimizer.exe.config'
$manifest = Join-Path $root 'app.manifest'
Copy-Item (Join-Path $root 'App.config') $outCfg -Force

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    "/win32manifest:$manifest",
    "/out:$outExe",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Management.dll',
    '/reference:System.Runtime.Serialization.dll',
    '/reference:System.ServiceProcess.dll',
    '/reference:System.Windows.Forms.dll',
    (Join-Path $root 'Program.cs'),
    (Join-Path $root 'HardwareProbe.cs'),
    (Join-Path $root 'OptimizerEngine.cs'),
    (Join-Path $root 'MainForm.cs'),
    (Join-Path $root 'SelfTest.cs')
)

& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilazione fallita con codice $LASTEXITCODE"
}

Write-Host "Build completata: $outExe"
