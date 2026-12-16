@echo off
REM ==========================================================
REM  Trancheur - copie des DLL d'interoperabilite SolidWorks
REM  vers src\lib (a lancer si Visual Studio ne trouve pas
REM  l'espace de noms 'SolidWorks').
REM  Phoebus du F.L.A.L.
REM ==========================================================
setlocal
set "LIB=%~dp0lib"
if not exist "%LIB%" mkdir "%LIB%"

powershell -NoProfile -ExecutionPolicy Bypass -Command ^
 "$names='SolidWorks.Interop.sldworks.dll','SolidWorks.Interop.swconst.dll','SolidWorks.Interop.swpublished.dll';" ^
 "$dirs=@();" ^
 "foreach($v in 2025,2024,2023,2022,2021){ $k='HKLM:\SOFTWARE\SolidWorks\SOLIDWORKS '+$v+'\Setup'; $p=(Get-ItemProperty -Path $k -ErrorAction SilentlyContinue).'SolidWorks Folder'; if($p){ $dirs+=(Join-Path $p 'api\redist'); $dirs+=$p } };" ^
 "$dirs+='C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\api\redist','C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS','D:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\api\redist','D:\Program Files\SOLIDWORKS Corp\SOLIDWORKS';" ^
 "$src=$dirs | Where-Object { $_ -and (Test-Path (Join-Path $_ $names[0])) } | Select-Object -First 1;" ^
 "if(-not $src){ Write-Host 'Recherche dans Program Files (patience)...'; $f=Get-ChildItem 'C:\Program Files','D:\Program Files' -Recurse -Filter $names[0] -ErrorAction SilentlyContinue | Select-Object -First 1; if($f){ $src=$f.DirectoryName } };" ^
 "if(-not $src){ $g=Get-ChildItem 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\SolidWorks.Interop.sldworks' -Recurse -Filter $names[0] -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1; if($g){ foreach($n in $names){ $b=[IO.Path]::GetFileNameWithoutExtension($n); $h=Get-ChildItem ('C:\Windows\Microsoft.NET\assembly\GAC_MSIL\'+$b) -Recurse -Filter $n -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1; if($h){ Copy-Item $h.FullName '%LIB%' -Force; Write-Host ('Copie (GAC) : '+$h.FullName) } }; exit 0 } };" ^
 "if(-not $src){ Write-Host '[ERREUR] DLL SolidWorks introuvables. Copiez-les a la main dans src\lib.'; exit 1 };" ^
 "Write-Host ('DLL trouvees dans : '+$src); foreach($n in $names){ Copy-Item (Join-Path $src $n) '%LIB%' -Force; Write-Host ('Copie : '+$n) }"

if errorlevel 1 (
  pause
  exit /b 1
)
echo.
echo Termine. Dans Visual Studio : Generer ^> Regenerer la solution.
pause
endlocal
