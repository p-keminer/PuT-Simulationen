[CmdletBinding()]
param(
    [string] $LabVIEWRoot
)

$ErrorActionPreference = 'Stop'
$installer = Join-Path $PSScriptRoot '..\Gemeinsam\tools\Install-LabVIEWLibrary.ps1'
$source = Join-Path $PSScriptRoot 'LabVIEW'
$files = @(
    'PuT4 DAQ Signal erfassen.vi'
    'PuT4 DAQ Signal erzeugen.vi'
    'Bausteine\PuT4 DAQ Messauftrag einstellen.vi'
    'Bausteine\PuT4 DAQ Daten lesen und schreiben.vi'
    'Intern\PuT4 DAQ.vi'
    'Intern\PuT4 TCP Austausch.vi'
)
$expressFiles = @(
    'PuT4 Virtual DAQSource.llb'
    '_PuT4 Virtual DAQConfig.llb'
    'PuT4 Express DAQ.vi'
    'PuT4 Express TCP Austausch.vi'
)

& $installer -LabVIEWRoot $LabVIEWRoot -Source (Join-Path $source 'Express') `
    -LibraryPath '_express\PuT4' -LibraryName 'PuT4 Virtual DAQ (Express)' -Files $expressFiles
& $installer -LabVIEWRoot $LabVIEWRoot -Source $source `
    -LibraryPath 'PuT4' -LibraryName 'PuT-4 DAQ' -Files $files
