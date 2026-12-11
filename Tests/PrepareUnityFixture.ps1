param([Parameter(Mandatory=$true)][string]$RunDirectory)
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'VerifyDemoPlay.ps1') -RunDirectory $RunDirectory | Out-Null
$manifest=Join-Path $RunDirectory 'moved-package/manifest.json'
$d=[PromptMatrixStudio.ViewModels.DemoPlayModel]::new()
if(-not $d.TryLoad($manifest) -or -not $d.TryStart() -or -not $d.TryPlay($d.AvailableActions[0])){throw $d.Message}
$package=Get-Content $manifest -Raw | ConvertFrom-Json
$scene=$package.scenes[0]
$oracle=[ordered]@{
 character_id=$scene.character_id;customer_id=$d.SelectedCustomer.Id
 interaction_type_id=$scene.interaction_type_id;action_id=$scene.action_id;reaction_id=$scene.reaction_id
 candidate_id=$d.ResultCandidateId;dialogue=$d.ResultDialogue;narration=$d.ResultNarration
 image_sha256=(Get-FileHash (Join-Path (Split-Path $manifest -Parent) $scene.variants[0].image)).Hash.ToLowerInvariant()
}
[IO.File]::WriteAllText((Join-Path $RunDirectory 'wpf-oracle.json'),($oracle|ConvertTo-Json -Depth 10))
Write-Output $manifest
