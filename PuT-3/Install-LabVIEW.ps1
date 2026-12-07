[CmdletBinding()]
param(
    [string] $LabVIEWRoot
)

$installer = Join-Path $PSScriptRoot '..\Gemeinsam\tools\Install-LabVIEWLibrary.ps1'
$files = @('Virtual DAQSource.llb', '_Virtual DAQConfig.llb', 'PuT3 DAQ.vi', 'PuT3 TCP Austausch.vi')

& $installer -LabVIEWRoot $LabVIEWRoot -Source (Join-Path $PSScriptRoot 'LabVIEW\Intern') `
    -LibraryPath '_express\PuT3' -LibraryName 'Virtual DAQ' -Files $files
