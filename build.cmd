@echo off
rem Rebuilds Scan2Sides.exe on Windows with the C# compiler that ships with .NET Framework 4.x.
rem No Visual Studio or downloads needed. Run from this folder.
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (echo Could not find csc.exe from .NET Framework 4. & exit /b 1)
"%CSC%" /nologo /target:winexe /optimize+ /out:Scan2Sides.exe /win32icon:assets\app.ico ^
  /resource:assets\app.ico,Scan2Sides.app.ico /resource:assets\logo.png,Scan2Sides.logo.png ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll ^
  /recurse:src\*.cs
if errorlevel 1 (echo Build failed. & exit /b 1)
echo Built Scan2Sides.exe
