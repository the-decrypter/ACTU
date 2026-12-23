$ErrorActionPreference="Stop"
$fx='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$argsList=@('/nologo','/target:exe','/main:ACTU.Smoke','/out:smoke.exe','/define:ACTU_DESIGN_PREVIEW','/r:System.Web.Extensions.dll','/r:System.Xaml.dll',"/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll")
& "$fx\csc.exe" @argsList src\*.cs smoke.cs
if($LASTEXITCODE -eq 0){& .\smoke.exe}