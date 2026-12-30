$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
Copy-Item -LiteralPath ../downloads/gta6-custom-radio.asi -Destination Assets/CovenantGlass.asi -Force
if((Get-FileHash Assets/CovenantGlass.asi).Hash -ne "4EA9855791E0205D569DD91A940844B44DC20DCC197847BE912D54E113CAF1A6"){throw 'Glass package mismatch'}
$version=(Get-Content ./Version.txt -Raw).Trim()
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Expected major.minor.patch'}
Set-Content -Path AssemblyVersion.g.cs -Value ('[assembly:System.Reflection.AssemblyVersion("'+$version+'.0")]') -Encoding ASCII
$fx="$env:windir/Microsoft.NET/Framework64/v4.0.30319"
$csc=Get-ChildItem "$env:ProgramFiles/dotnet/sdk/*/Roslyn/bincore/csc.dll" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
$opts=@('/nologo','/nostdlib+','/target:winexe','/optimize+','/deterministic+','/platform:x64','/unsafe','/langversion:latest','/win32icon:Assets/app.ico','/codepage:65001')
foreach($n in 'mscorlib netstandard Microsoft.VisualBasic System.Runtime System System.Management System.Core System.Xml System.Xml.Linq System.Data System.Xaml System.Runtime.Serialization System.Web.Extensions System.Web System.IO.Compression System.IO.Compression.FileSystem System.Drawing System.Windows.Forms System.Net.Http System.Runtime.WindowsRuntime Microsoft.CSharp System.Configuration System.Security System.Numerics'.Split(' ')){$opts+="/r:$fx/$n.dll"}
foreach($n in 'System.Speech PresentationFramework PresentationCore WindowsBase System.Windows.Presentation UIAutomationTypes UIAutomationProvider WindowsFormsIntegration'.Split(' ')){$opts+="/r:$fx/WPF/$n.dll"}
foreach($n in 'Foundation Media Storage System ApplicationModel Graphics UI Management'.Split(' ')){$opts+="/r:$env:windir/System32/WinMetadata/Windows.$n.winmd"}
Get-ChildItem Assets/*.dll | ForEach-Object {$opts+="/r:Assets/$($_.Name)"}
Get-ChildItem Assets/* -File -Exclude app.ico,Atlas.pack,SeedAtlas.bin,Cubiomes-LICENSE.txt,Seedcraft-LICENSE.txt | ForEach-Object {$opts+="/resource:$($_.Directory.Name)/$($_.Name),$($_.Name)"}
$common=$opts | Where-Object {$_ -notmatch '^/resource:'}
$opts+='/out:CovenantRadio.exe','/main:Covenant.Shell'
Get-ChildItem *.cs -Exclude Setup.cs | ForEach-Object {$opts+=$_.Name}
dotnet $csc.FullName /noconfig @opts
if($LASTEXITCODE -ne 0){throw 'Build failed'}
dotnet $csc.FullName /noconfig @common /main:Setup /out:CovenantRadioSetup.exe /resource:CovenantRadio.exe,CovenantRadio.exe /resource:Assets/vice.png,vice.png AssemblyVersion.g.cs Setup.cs
if($LASTEXITCODE -ne 0){throw 'Setup build failed'}
