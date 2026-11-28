[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$gameRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$repoRoot=[IO.Path]::GetFullPath((Join-Path $gameRoot '..\..'))
$artifact=Join-Path $repoRoot ('artifacts\guaji-fumo\local-'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $artifact | Out-Null
dotnet build (Join-Path $gameRoot 'GameValueEditor.Modules.GuajiFumo.csproj') -c Release --nologo
if($LASTEXITCODE -ne 0){throw 'Module build failed'}
$staging=Join-Path $artifact 'package'
New-Item -ItemType Directory -Path $staging | Out-Null
Copy-Item -LiteralPath (Join-Path $gameRoot 'bin\Release\net8.0-windows\GameValueEditor.Modules.GuajiFumo.dll') -Destination $staging
Copy-Item -LiteralPath (Join-Path $gameRoot 'module.json') -Destination $staging
$manifest=Get-Content -LiteralPath (Join-Path $staging 'module.json') -Raw | ConvertFrom-Json
$archive=Join-Path $artifact "GameValueEditor.Module.GuajiFumo-v$($manifest.version)-local.zip"
Compress-Archive -LiteralPath (Join-Path $staging 'GameValueEditor.Modules.GuajiFumo.dll'),(Join-Path $staging 'module.json') -DestinationPath $archive
[pscustomobject]@{Archive=$archive;Sha256=(Get-FileHash -LiteralPath $archive).Hash;LocalOnly=$true} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $artifact 'package-receipt.json') -Encoding utf8
Write-Output $archive
