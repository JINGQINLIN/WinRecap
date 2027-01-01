@echo off
setlocal
cd /d "%~dp0"
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%NET%\csc.exe" set NET=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
if not exist dist mkdir dist
set OPT=/nologo /codepage:65001 /optimize+ /highentropyva+ /lib:"%NET%\WPF" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Management.dll /r:System.Windows.Forms.dll /r:System.Xml.dll /r:System.Xaml.dll /r:Microsoft.VisualBasic.dll /r:Microsoft.CSharp.dll /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:UIAutomationTypes.dll
set RES=/resource:src\template.html,template.html /resource:src\recap.js,recap.js /resource:src\scenes.js,scenes.js /resource:src\changes.txt,changes.txt /resource:src\ui\theme.xaml,theme.xaml /resource:src\ui\onboarding.xaml,onboarding.xaml /resource:src\ui\main.xaml,main.xaml /resource:src\ui\setup.xaml,setup.xaml
"%NET%\csc.exe" %OPT% %RES% /warnaserror+ /target:winexe /main:WinRecap.Program /win32icon:src\app.ico /win32manifest:src\app.manifest /out:dist\WinRecap.exe src\*.cs || exit /b 1
"%NET%\csc.exe" %OPT% %RES% /resource:dist\WinRecap.exe,WinRecap.exe /warnaserror+ /target:winexe /main:WinRecap.SetupProgram /win32icon:src\app.ico /win32manifest:src\app.manifest /out:dist\WinRecapSetup.exe src\*.cs src\setup\Setup.cs || exit /b 1
echo Built dist\WinRecap.exe and dist\WinRecapSetup.exe
