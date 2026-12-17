$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$exe=Join-Path $root 'Tail2\Tail2.exe'
$tests=Join-Path $root 'tests'
$source=Join-Path $PSScriptRoot 'App.cs'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /r:System.Windows.Forms.DataVisualization.dll /r:System.IO.Compression.dll "/out:$exe" $source
if ($LASTEXITCODE -ne 0) {throw '编译失败。请检查编译输出并确认目标程序已关闭。'}
$proc=Start-Process -WindowStyle Hidden -Wait -PassThru -FilePath $exe -WorkingDirectory $tests -ArgumentList '--test samples'
if ($proc.ExitCode -ne 0) {throw '运行测试失败'}
Get-Content -LiteralPath (Join-Path $tests 'check.txt') -Encoding UTF8
