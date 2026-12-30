param([switch]$Test,[switch]$Interactive,[switch]$CheckDiscovery)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '请使用带 .NET Framework 4.8 的 64 位 Windows。' }
function Invoke-CSharpBuild {
    & $compiler /nologo /platform:anycpu /codepage:65001 /optimize+ /warn:4 /warnaserror+ /r:System.Management.dll @args
    if ($LASTEXITCODE -ne 0) { throw "编译失败 ($LASTEXITCODE)" }
}
New-Item -ItemType Directory -Path 'dist' -Force | Out-Null
Invoke-CSharpBuild /target:winexe /win32manifest:src\app.manifest /out:dist\UsbDriveInspector.exe 'src\*.cs'
Write-Output '已编译 dist\UsbDriveInspector.exe'
if ($Test -or $CheckDiscovery) {
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('UsbInspectorTests-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tmp | Out-Null
    try {
        Invoke-CSharpBuild /target:exe /main:UsbDriveInspector.Devices "/out:$tmp\DiscoveryChecks.exe" 'src\*.cs' tests\DiscoveryChecks.cs
        & "$tmp\DiscoveryChecks.exe"
        if ($LASTEXITCODE -ne 0) { throw "设备识别验证失败 ($LASTEXITCODE)" }
        if (!$Test) { return }
        Invoke-CSharpBuild /target:winexe "/out:$tmp\Holder.exe" tests\Holder.cs
        Invoke-CSharpBuild /target:exe /main:UsbDriveInspector.TestDriver "/out:$tmp\Checks.exe" 'src\*.cs' tests\Checks.cs
        if ($Interactive) { & "$tmp\Checks.exe" --interactive } else { & "$tmp\Checks.exe" }
        if ($LASTEXITCODE -ne 0) { throw "验证未通过 ($LASTEXITCODE)" }
    } finally {
        foreach($name in @('DiscoveryChecks.exe','Checks.exe','Holder.exe','first-test.txt','second-test.txt')) {
            $path = Join-Path $tmp $name
            if(Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue }
        }
        if(!(Get-ChildItem -LiteralPath $tmp -Force)) { Remove-Item -LiteralPath $tmp -ErrorAction SilentlyContinue }
    }
}
} finally { Pop-Location }
