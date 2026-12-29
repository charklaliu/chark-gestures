@echo off
cd /d "%~dp0"
set "fx=%windir%\Microsoft.NET\Framework64\v4.0.30319"
"%fx%\csc.exe" /nologo /resource:Chark.ico,appicon /resource:BouncyCastle.Cryptography.dll.gz,crypto-gzip /resource:BouncyCastle-LICENSE.md,crypto-license /resource:UpdatePublic.key,update-public-key /r:BouncyCastle.Cryptography.dll /win32icon:Chark.ico /target:winexe /platform:x64 /lib:"%fx%\WPF" /r:Accessibility.dll,UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll,System.IO.Compression.dll,System.Web.Extensions.dll,System.Net.Http.dll,System.Security.dll,WindowsFormsIntegration.dll /resource:Settings.xaml,settings /out:CharkGestures.exe Gestures.cs Translation.cs HttpTranslation.cs UpdateSources.cs InputHealth.cs
exit /b %errorlevel%





