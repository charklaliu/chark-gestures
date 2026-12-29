@echo off
cd /d "%~dp0"
call build.cmd
if errorlevel 1 exit /b 1
powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop';$v=[Reflection.AssemblyName]::GetAssemblyName((Resolve-Path '.\CharkGestures.exe').Path).Version.ToString(3);New-Item -ItemType Directory -Force -Path 'dist'|Out-Null;$out='dist\CharkGestures-'+$v+'.exe';Copy-Item -LiteralPath '.\CharkGestures.exe' -Destination $out -Force;Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem;$zip=[IO.Compression.ZipFile]::Open((Join-Path $pwd ('dist\CharkGestures-Windows-'+$v+'.zip')),[IO.Compression.ZipArchiveMode]::Update);try{$name=[IO.Path]::GetFileName($out);$entry=$zip.GetEntry($name);if($entry){$entry.Delete()};[void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $pwd $out),$name)}finally{$zip.Dispose()};Write-Host $out"
