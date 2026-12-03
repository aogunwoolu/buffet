$ErrorActionPreference = 'Stop'
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Definition
Install-ChocolateyZipPackage -PackageName 'buffet' -Url64bit 'https://github.com/aogunwoolu/buffet/releases/download/v0.1.1/Buffet-0.1.1-standalone.zip' -Checksum64 '0c95858d2eb46888e0583ca50c133068151b9881e8174a480018bd31966da78d' -ChecksumType64 'sha256' -UnzipLocation $toolsDir
Install-ChocolateyShortcut -ShortcutFilePath "$([Environment]::GetFolderPath('Programs'))\Buffet.lnk" -TargetPath "$toolsDir\Buffet.exe"
