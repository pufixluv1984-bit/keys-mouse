# Builds dist\KeysMouse.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# No SDK or downloads needed.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
New-Item -ItemType Directory -Force (Join-Path $root 'dist') | Out-Null
$web = Join-Path $root 'web'
& $csc /nologo /target:winexe /optimize+ /platform:anycpu `
  /out:"$root\dist\KeysMouse.exe" `
  /win32manifest:"$root\src\app.manifest" `
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
  /resource:"$web\overlay.html,overlay.html" `
  /resource:"$web\settings.html,settings.html" `
  /resource:"$web\widget.js,widget.js" `
  "$root\src\KeysMouse.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Get-Item "$root\dist\KeysMouse.exe" | Select-Object Name, Length
