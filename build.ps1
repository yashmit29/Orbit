param([switch]$Test,[string]$SigningThumbprint,[string]$TimestampServer)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$net = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
New-Item -Path .\bin -ItemType Directory -Force | Out-Null
$refs = 'PresentationCore','PresentationFramework','WindowsBase' | ForEach-Object { "/reference:$net\WPF\$_.dll" }
# Draw the same vector mark used in the window at several native icon sizes.
Add-Type -AssemblyName System.Drawing
$images = foreach ($edge in @(16,32,48,64,128)) {
    $bitmap = [System.Drawing.Bitmap]::new($edge,$edge)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.ScaleTransform($edge / 64.0,$edge / 64.0)
    $graphics.Clear([System.Drawing.Color]::FromArgb(12,15,21))
    $aqua = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(100,230,255),5)
    $silver = [System.Drawing.Pen]::new([System.Drawing.Color]::White,3)
    $graphics.DrawPolygon($aqua,[System.Drawing.Point[]]@([System.Drawing.Point]::new(12,42),[System.Drawing.Point]::new(32,10),[System.Drawing.Point]::new(52,23),[System.Drawing.Point]::new(32,54)))
    $graphics.DrawLine($silver,4,39,60,25)
    $stream = [System.IO.MemoryStream]::new()
    $bitmap.Save($stream,[System.Drawing.Imaging.ImageFormat]::Png)
    [PSCustomObject]@{ Edge=$edge; Bytes=$stream.ToArray() }
    $stream.Dispose()
    $aqua.Dispose()
    $silver.Dispose()
    $graphics.Dispose()
    $bitmap.Dispose()
}
$icon = [System.IO.BinaryWriter]::new([System.IO.File]::Create("$PSScriptRoot\bin\Orbit.ico"))
try {
    $icon.Write([int16]0)
    $icon.Write([int16]1)
    $icon.Write([int16]$images.Count)
    $offset = 6 + 16*$images.Count
    foreach ($im in $images) {
        $icon.Write([byte[]]@($im.Edge,$im.Edge,0,0,1,0,32,0))
        $icon.Write([int]$im.Bytes.Length)
        $icon.Write([int]$offset)
        $offset += $im.Bytes.Length
    }
    foreach ($im in $images) { $icon.Write([byte[]]$im.Bytes) }
} finally { $icon.Dispose() }
& "$net\csc.exe" /nologo /win32icon:bin\Orbit.ico /target:winexe /platform:x64 /optimize+ /utf8output /codepage:65001 /out:bin\Orbit.exe /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.Management.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll @refs src\*.cs
if ($LASTEXITCODE) { throw "Compiler returned $LASTEXITCODE" }
if ($SigningThumbprint) {
    if (!$TimestampServer) { throw 'Specify a timestamp server when signing a release.' }
    $cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
        Where-Object Thumbprint -eq $SigningThumbprint
    if (!$cert -or !$cert.HasPrivateKey) { throw 'The code signing certificate and private key must be available.' }
    $signature = Set-AuthenticodeSignature -FilePath .\bin\Orbit.exe -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $TimestampServer
    if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate) {
        throw "Orbit signature or timestamp verification failed ($($signature.Status))."
    }
}
if ($Test) {
    $p = Start-Process -FilePath "$PSScriptRoot\bin\Orbit.exe" -ArgumentList '--test' -WindowStyle Hidden -Wait -PassThru
    Get-Content .\bin\test.txt
    if ($p.ExitCode) { throw "Tests returned $($p.ExitCode)" }
}
