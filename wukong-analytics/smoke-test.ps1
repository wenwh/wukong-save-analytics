param([string]$Dotnet = 'dotnet')
$ErrorActionPreference = 'Stop'
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('wukong-test-' + [guid]::NewGuid())
$source = New-Item -ItemType Directory -Path "$testRoot/saves/nested" -Force
$out = "$testRoot/results"
$file = Join-Path $source 'test.sav'
[IO.File]::WriteAllBytes($file, [byte[]](1,2,3,4))
$original = (Get-FileHash $file).Hash
& $Dotnet run --project "$PSScriptRoot/Wukong.Analytics.csproj" -- --path "$testRoot/saves" --output $out --once
if ($LASTEXITCODE -ne 0) { throw 'First scan failed' }
& $Dotnet run --project "$PSScriptRoot/Wukong.Analytics.csproj" -- --path "$testRoot/saves" --output $out --once
if ($LASTEXITCODE -ne 0) { throw 'Second scan failed' }
if (@(Get-ChildItem $out -Filter *.json).Count -ne 1) { throw 'Dedup failed' }
if ((Get-FileHash $file).Hash -ne $original) { throw 'Source changed' }
$result = Get-Content (Get-ChildItem $out -Filter *.json)[0].FullName -Raw | ConvertFrom-Json
if ($result.parse.status -ne 'unsupported') { throw 'Placeholder status incorrect' }
[IO.File]::WriteAllBytes($file, [byte[]](5,6,7))
& $Dotnet run --project "$PSScriptRoot/Wukong.Analytics.csproj" -- --path "$testRoot/saves" --output $out --once
if ($LASTEXITCODE -ne 0 -or @(Get-ChildItem $out -Filter *.json).Count -ne 2) { throw 'Changed content not captured' }
Write-Output "PASS: recursive scan, persistent dedup, source preservation, changed content. Fixtures: $testRoot"
