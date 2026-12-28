#requires -Version 7.0
param([ValidateRange(1,1000000)][int]$Count = 5000)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$d = Join-Path $root 'UnityGame/Assets/PromptMatrixGame/Runtime'
Add-Type -Path "$d/NormalPlaySession.cs","$d/NormalPlaySessionV2.cs","$PSScriptRoot/PersonalityTrials.cs" -CompilerOptions '/define:DEBUG','/optimize-'
$out = New-Item -ItemType Directory -Force -Path "$root/TestResults/Stage19B"
[PromptMatrixGame.Rules.PersonalityTrials]::Run($Count,$false) | Set-Content "$out/reactions.csv"
[PromptMatrixGame.Rules.PersonalityTrials]::Run($Count,$true) | Set-Content "$out/mixed.csv"
