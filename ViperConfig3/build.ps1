# ViperConfig 3 Windows 一键本地编译脚本（零第三方依赖，仅需 .NET Framework 4.x 或 .NET SDK）
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

if (Get-Command dotnet -ErrorAction SilentlyContinue) {
    dotnet build .\ViperConfig3.csproj -c Release
    Write-Host "Build OK -> .\bin\Release\net48\ViperConfig3.exe" -ForegroundColor Green
} else {
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (!(Test-Path $csc)) { throw "未找到 dotnet SDK 或 .NET Framework 4.x csc.exe" }
    New-Item -ItemType Directory -Force -Path ".\out" | Out-Null
    & $csc /nologo /target:winexe /platform:x64 /optimize+ `
        /out:.\out\ViperConfig3.exe `
        /win32icon:.\app.ico `
        /resource:.\app_icon.png,OpenMouseHub.app_icon.png `
        /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
        .\Core\*.cs .\V3\*.cs
    Write-Host "Build OK -> .\out\ViperConfig3.exe" -ForegroundColor Green
}
