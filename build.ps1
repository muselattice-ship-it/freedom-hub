param([switch]$Check)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
Add-Type -AssemblyName System.Drawing
$img=[System.Drawing.Bitmap]::new(64,64)
$graphics=[System.Drawing.Graphics]::FromImage($img)
$graphics.SmoothingMode='AntiAlias'
$rect=[System.Drawing.Drawing2D.GraphicsPath]::new()
foreach($a in @(@(0,0,180),@(35,0,270),@(35,35,0),@(0,35,90))){$rect.AddArc($a[0],$a[1],28,28,$a[2],90)}
$rect.CloseFigure()
$brush=[System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#116A60'))
$graphics.FillPath($brush,$rect)
$pts=[System.Drawing.Point[]]@(@(16,14),@(51,14),@(45,22),@(24,22),@(24,30),@(43,30),@(37,38),@(24,38),@(24,50),@(16,50) | ForEach-Object {[System.Drawing.Point]::new($_[0],$_[1])})
$graphics.FillPolygon([System.Drawing.Brushes]::White,$pts)
$ico=[System.Drawing.Icon]::FromHandle($img.GetHicon())
$file=[System.IO.File]::Create((Join-Path $PSScriptRoot 'FreedomHub.ico'))
$ico.Save($file)
$file.Dispose();$ico.Dispose();$graphics.Dispose();$img.Dispose();$rect.Dispose();$brush.Dispose()
$name=if($Check){'DesktopCheck'}else{'FreedomHub'}
if($PSVersionTable.PSVersion.Major -lt 7){
 $opts=@('/nologo','/target:winexe','/optimize+','/codepage:65001','/win32icon:FreedomHub.ico',"/lib:$framework\WPF",'/r:System.Web.Extensions.dll,System.Drawing.dll,System.Windows.Forms.dll',"/out:$name.exe")
 if($Check){$opts+=@('/define:CHECK','DesktopCheck.cs')}
 & "$framework\csc.exe" @opts Desktop.cs Reader.cs
 if($LASTEXITCODE -ne 0){throw 'Compilation failed'}
 return
}
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@('mscorlib','System','System.Core','System.Xml','System.Web.Extensions','System.Drawing','System.Windows.Forms' | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$framework\$_.dll") })
$files=@('Desktop.cs','Reader.cs')
if($Check){$files+='DesktopCheck.cs'}
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@($files | ForEach-Object {
 $code=[IO.File]::ReadAllText("$PSScriptRoot\$_")
 if($Check){$code="#define CHECK"+[Environment]::NewLine+$code}
 [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code)
})
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::WindowsApplication)
$app=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($name,$trees,$refs,$options)
$iconStream=[IO.File]::OpenRead("$PSScriptRoot\FreedomHub.ico")
$win32=$app.CreateDefaultWin32Resources($true,$false,$null,$iconStream)
$bin=[IO.MemoryStream]::new()
$result=$app.Emit($bin,$null,$null,$win32,$null)
$iconStream.Dispose();$win32.Dispose()
$result.Diagnostics | ForEach-Object {$_.ToString()}
if(!$result.Success){throw 'Compilation failed'}
[IO.File]::WriteAllBytes("$PSScriptRoot\$name.exe",$bin.ToArray())
$bin.Dispose()


