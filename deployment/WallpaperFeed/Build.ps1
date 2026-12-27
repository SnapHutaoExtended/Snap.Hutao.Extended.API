[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$destination = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$path = Join-Path $destination 'Snap.Hutao.Extended.WallpaperFeed.exe'
& $compiler /nologo /target:exe /optimize+ /platform:x64 /r:System.ServiceProcess.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll "/out:$path" (Join-Path $PSScriptRoot WallpaperFeed.cs)
if ($LASTEXITCODE -ne 0) { throw 'Wallpaper feed build failed.' }
Get-Item -LiteralPath $path
