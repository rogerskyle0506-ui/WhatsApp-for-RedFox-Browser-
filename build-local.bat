@echo off
echo Building WhatsApp Tray for r3dfox locally on Windows...
if not exist dist mkdir dist

powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "Add-Type -AssemblyName System.IO.Compression; Add-Type -AssemblyName System.IO.Compression.FileSystem; $xpi = Join-Path (Get-Location) 'dist\whatsapp-r3dfox-addon.xpi'; if (Test-Path $xpi) { Remove-Item $xpi -Force }; $ext = (Resolve-Path 'extension').Path; $z = [System.IO.Compression.ZipFile]::Open($xpi, 'Create'); Get-ChildItem $ext -Recurse -File | ForEach-Object { $rel = $_.FullName.Substring($ext.Length + 1).Replace('\','/'); [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $_.FullName, $rel, 'Optimal') | Out-Null }; $z.Dispose()"

set CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /win32icon:assets\app.ico /out:dist\WhatsAppTrayHost.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll native-host\WhatsAppTrayHost.cs
if errorlevel 1 goto err

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /win32icon:assets\app.ico /out:dist\WhatsAppLauncher.exe /r:System.Windows.Forms.dll launcher\WhatsAppLauncher.cs
if errorlevel 1 goto err

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /win32icon:assets\app.ico /out:dist\WhatsApp-r3dfox-Setup.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:dist\WhatsAppTrayHost.exe,WhatsAppTrayHost.exe /resource:dist\WhatsAppLauncher.exe,WhatsAppLauncher.exe /resource:dist\whatsapp-r3dfox-addon.xpi,whatsapp-r3dfox-addon.xpi installer\Setup.cs
if errorlevel 1 goto err

echo.
echo Done! Your installer is ready at: dist\WhatsApp-r3dfox-Setup.exe
pause
exit /b 0

:err
echo Build failed. Make sure .NET Framework 4.0+ is installed.
pause
exit /b 1
