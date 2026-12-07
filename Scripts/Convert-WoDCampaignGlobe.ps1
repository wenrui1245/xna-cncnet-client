param(
    [Parameter(Mandatory)][string]$SourceMap,
    [Parameter(Mandatory)][string]$HistoricalSvg,
    [Parameter(Mandatory)][string]$ChinaRegions,
    [Parameter(Mandatory)][string]$ChinaIslandBorders,
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $PSScriptRoot '../DXMainClient/CampaignAssets' }
$outputPath = [IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($OutputDirectory)).FullName

Add-Type -AssemblyName System.Drawing, PresentationCore, WindowsBase, System.Web.Extensions
Add-Type -ReferencedAssemblies System.Drawing, PresentationCore, WindowsBase, System.Web.Extensions, System.Xaml, System.Xml, System.Core -Path (Join-Path $PSScriptRoot 'WoDCampaignMapProjection.cs')
[CampaignMapProjection]::Convert((Resolve-Path -LiteralPath $SourceMap).Path,
    (Resolve-Path -LiteralPath $HistoricalSvg).Path,
    (Resolve-Path -LiteralPath $ChinaRegions).Path,
    (Resolve-Path -LiteralPath $ChinaIslandBorders).Path, (Join-Path $PSScriptRoot 'WoDCampaignSmallStates.json'), $outputPath)
