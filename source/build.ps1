param([string]$OutputName = '616WARE.exe')
$ErrorActionPreference = 'Stop'
$framework = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$wfi = (Get-ChildItem 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\WindowsFormsIntegration' -Recurse -Filter '*.dll' | Select-Object -First 1).FullName
$refs = @('System.dll','System.Core.dll','System.Xml.dll','System.Web.Extensions.dll','System.Drawing.dll','System.Windows.Forms.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','System.Xaml.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
Push-Location $PSScriptRoot
try {
    & "$framework\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ "/out:$OutputName" @refs /reference:$wfi /reference:Microsoft.Web.WebView2.Core.dll /reference:Microsoft.Web.WebView2.Wpf.dll /reference:MoonSharp.Interpreter.dll Native.cs Engine.cs Engine.Core.cs Engine.Sample.cs Engine.Aim.cs Engine.Silent.cs Engine.Extra.cs Engine.Tung.cs Lua.cs Art.cs App.cs WebHost.cs Kernel.cs Launcher.cs Offsets.cs
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    Write-Output "Built $PSScriptRoot\$OutputName"
} finally { Pop-Location }
