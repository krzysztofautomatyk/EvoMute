<# .SYNOPSIS Restores the Inno Setup compiler from NuGet and returns its path. #>
$project = Join-Path (Split-Path $PSScriptRoot) 'installer/Installer.csproj'
dotnet restore $project -v q | Out-Null
$inno = (dotnet msbuild $project -t:PrintInnoPath -nologo -nr:false | Select-String 'INNO=(.+)$').Matches[0].Groups[1].Value.Trim()
(Get-ChildItem $inno -Recurse -Filter ISCC.exe | Select-Object -First 1).FullName
