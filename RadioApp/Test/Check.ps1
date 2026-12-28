param([switch]$Live)
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
$p=Start-Process -WindowStyle Hidden -FilePath ../CovenantRadioSetup.exe -ArgumentList '--smoke' -PassThru
if(!$p.WaitForExit(10000) -or $p.ExitCode -ne 0 -or (Get-FileHash CovenantRadio.exe).Hash -ne (Get-FileHash ../CovenantRadio.exe).Hash){throw 'Setup failed'}
if(!$Live){
 $restart=Start-Process -WindowStyle Hidden -FilePath ../CovenantRadioSetup.exe -ArgumentList '--test-restart' -PassThru
 if(!$restart.WaitForExit(30000) -or $restart.ExitCode -ne 0){throw 'Restart test failed'}
}
$csc=Get-ChildItem "$env:ProgramFiles/dotnet/sdk/*/Roslyn/bincore/csc.dll" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
$fx="$env:windir/Microsoft.NET/Framework64/v4.0.30319"
dotnet $csc.FullName /noconfig /nologo /platform:x64 /r:$fx/mscorlib.dll /r:$fx/System.dll /r:$fx/System.Core.dll /r:$fx/System.Net.Http.dll /r:$fx/System.Web.Extensions.dll /r:$fx/System.IO.Compression.dll /r:$fx/System.IO.Compression.FileSystem.dll /resource:../Assets/ports.json,ports.json ../RadioInstaller.cs ../RadioUpdates.cs ../AssemblyVersion.g.cs Check.cs
if($LASTEXITCODE){throw 'Test build failed'}
if($Live){./Check.exe live}else{./Check.exe}
if($LASTEXITCODE){throw 'Test failed'}
