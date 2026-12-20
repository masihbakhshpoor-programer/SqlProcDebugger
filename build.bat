@echo off
rem Rebuild SqlProcDebugger.exe with the C# compiler built into Windows.
rem No extra installation is needed. ASCII only on purpose: cmd.exe
rem mangles Persian text inside .bat files.
setlocal
set CSC=
if exist "%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if defined CSC goto :build
if exist "%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if defined CSC goto :build
echo ERROR: csc.exe was not found. .NET Framework 4 is missing on this Windows.
pause
exit /b 1

:build
echo Building with %CSC% ...
"%CSC%" /nologo /codepage:65001 /target:winexe /platform:anycpu /out:"%~dp0SqlProcDebugger.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Data.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll /reference:System.Xml.Linq.dll "%~dp0src\Program.cs" "%~dp0src\MainForm.cs" "%~dp0src\MainForm.Logic.cs" "%~dp0src\ExecParser.cs"
if errorlevel 1 goto :failed
echo.
echo SUCCESS: SqlProcDebugger.exe was built next to this file.
echo Now run SqlProcDebugger.exe
pause
exit /b 0

:failed
echo.
echo BUILD FAILED. Send a screenshot of the error above.
pause
exit /b 1
