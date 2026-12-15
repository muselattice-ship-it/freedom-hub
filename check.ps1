$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
./build.ps1 -Check
$test=Join-Path ([IO.Path]::GetTempPath()) ("FreedomCheck_"+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $test | Out-Null
Copy-Item -Path DesktopCheck.exe,desktop_worker.py,recovery.py,core.py,yaml,samples -Destination $test -Recurse
Remove-Item -LiteralPath .\DesktopCheck.exe
$process=Start-Process -WindowStyle Hidden -FilePath "$test\DesktopCheck.exe" -ArgumentList '--demo' -WorkingDirectory $test -PassThru
Write-Output $test
$elapsed=[Diagnostics.Stopwatch]::StartNew()
while(!$process.HasExited -and $elapsed.Elapsed.TotalSeconds -lt 45){Start-Sleep -Milliseconds 150}
if(!$process.HasExited){$process.Kill();throw "Timeout"}
Write-Output "Exit code $($process.ExitCode), elapsed $($elapsed.Elapsed.TotalSeconds) s"
if(Test-Path "$test\checks.txt"){Get-Content "$test\checks.txt"}
if(Test-Path "$test\failure.txt"){Get-Content "$test\failure.txt"}
if($process.ExitCode -ne 0 -or !(Test-Path "$test\checks.txt") -or !(Select-String -Path "$test\checks.txt" -Pattern "^PASS$" -Quiet)){throw 'Checks failed'}



