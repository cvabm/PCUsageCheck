@echo off
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
set "SRC=%~dp0src"
"%CSC%" -nologo -codepage:65001 -optimize+ -target:winexe -platform:anycpu ^
  -win32manifest:"%SRC%\app.manifest" -win32icon:"%~dp0app.ico" -out:"%~dp0PCUsageCheck.exe" ^
  -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Data.dll -r:System.Core.dll -r:System.Xml.dll -r:System.Xml.Linq.dll ^
  "%SRC%\Program.cs" "%SRC%\MainForm.cs" "%SRC%\TraceData.cs" "%SRC%\Tables.cs" "%SRC%\SelfTest.cs"
if errorlevel 1 (
  echo BUILD FAILED
  exit /b 1
)
echo BUILD OK: %~dp0PCUsageCheck.exe
