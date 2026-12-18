param([string]$RunDirectory)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = if ($RunDirectory) { $RunDirectory } else { Join-Path $repo ('TestResults/IndependentExport-' + [guid]::NewGuid().ToString('N')) }
New-Item -ItemType Directory $dir | Out-Null
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new((Join-Path $dir 'characters.json'))
$export = $vm.DataExport
$export.OutputDirectory = Join-Path $dir 'packages'
$store = [PromptMatrixStudio.Services.CandidateStorage]::new((Join-Path $dir 'generated'))
$png = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=')
function Assert($ok,$label) {
    if (!$ok) { throw "$label $($export.InteractionInspection) $($export.AllInspection)" }
}
function New-Person($name,$role) {
    $vm.AddCharacter.Execute($null)
    $vm.SelectedCharacter.Name = $name
    $vm.SelectedCharacter.StudioRole = $role
    return $vm.SelectedCharacter
}
function New-Interaction($name) {
    $vm.InteractionList.AddInteraction.Execute($null)
    $type = $vm.InteractionList.SelectedInteraction
    $type.Name = $name
    foreach ($action in $type.Actions) { $action.Enabled = $action.Id -eq 'start' }
    return $type
}
function Set-Scenes($person,$type) {
    $vm.SelectedCharacter = $person
    $vm.InteractionList.SelectedInteraction = $type
    foreach ($item in $vm.Matrix.Cells) {
        $vm.Matrix.SelectedCell = $item
        $target = $vm.Matrix.CaptureGenerationTarget()
        $store.SaveImage($target,$png)
        $vm.InteractionText.Current.Adoption = [PromptMatrixStudio.Models.AdoptedScene]@{
            CandidateId=$target.Id; Dialogue="$($person.Name) $($type.Name) $($item.Label)"
            CustomerDialogue='PRIVATE-old'; PlayerDialogue='PRIVATE-old'; PreDialogueNarration='PRIVATE-old'
        }
    }
    $vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
}
function Read-Moved($name) {
    $source = (Resolve-Path -LiteralPath $export.LastExportDirectory).Path
    $dest = [IO.Path]::GetFullPath((Join-Path $dir $name))
    if ((Split-Path $source -Parent) -ne $export.OutputDirectory -or (Split-Path $dest -Parent) -ne $dir) { throw 'Unexpected test path' }
    Move-Item -LiteralPath $source -Destination $dest
    $data = [PromptMatrixStudio.Services.GamePackageStorage]::Load($dest)
    Assert ($data.SchemaVersion -eq 4 -and $data.Scenes.Count -eq @(Get-ChildItem (Join-Path $dest 'images') -File).Count) 'One image per employee cell'
    $raw = Get-Content (Join-Path $dest 'manifest.json') -Raw
    Assert ($raw -notmatch 'PRIVATE|customer_dialogue|player_dialogue|pre_dialogue_narration|"narration"') 'Exclude legacy fields and drafts'
    return $data
}
function Assert-Rejected($change,$label) {
    $copy = [PromptMatrixStudio.Services.GamePackageStorage]::Load((Join-Path $dir 'single'))
    & $change $copy
    try { [PromptMatrixStudio.Services.GamePackageStorage]::Validate($copy) }
    catch [IO.InvalidDataException] { return }
    throw "Invalid package accepted: $label"
}
$first = New-Person 'Alice' 'employee'
$tea = New-Interaction 'Tea'
Assert (!$export.UseIndependentText) 'Version 3 remains default'
$window = [PromptMatrixStudio.Views.MainWindow]::new($vm)
try {
    $toggle = $window.FindName('IndependentTextExport')
    $window.Content.Measure([Windows.Size]::new(1400,950))
    $window.Content.Arrange([Windows.Rect]::new(0,0,1400,950))
    [Windows.Threading.Dispatcher]::CurrentDispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::Background)
    $toggle.SetCurrentValue([Windows.Controls.Primitives.ToggleButton]::IsCheckedProperty,$true)
    Assert ($export.UseIndependentText) 'Version switch binding'
    $ruleToggle = $window.FindName('RuleVersion2Export')
    Assert (!$export.UseRuleVersion2) 'Rule 1 remains default'
    $ruleToggle.SetCurrentValue([Windows.Controls.Primitives.ToggleButton]::IsCheckedProperty,$true)
    Assert ($export.UseRuleVersion2) 'Rule 2 binding'
    $toggle.SetCurrentValue([Windows.Controls.Primitives.ToggleButton]::IsCheckedProperty,$false)
    Assert (!$export.UseRuleVersion2) 'Version 3 clears rule 2'
    $toggle.SetCurrentValue([Windows.Controls.Primitives.ToggleButton]::IsCheckedProperty,$true)
} finally { $window.Close() }
Assert (!$export.TryPrepareAll($true) -and $export.AllInspection -match '発言後の描写 6 件' -and $export.AllIssues.Count -eq 6 -and !(Test-Path $export.OutputDirectory)) 'Missing images block publication'
Set-Scenes $first $tea
Assert ($export.TryPrepareInteraction($false) -and $export.InteractionInspection -match '発言前の描写 6 件' -and !(Test-Path $export.OutputDirectory)) 'Optional count without publishing'
Assert ($export.TryPrepareInteraction($true)) 'Allow no partner or narration'
$empty = Read-Moved 'empty'
Assert ((Get-Content (Join-Path $dir 'empty/manifest.json') -Raw) -notmatch '"rule_version"') 'Default v4 omits rule'
$export.UseRuleVersion2=$true
Assert ($export.TryPrepareInteraction($true)) 'Rule 2 without customer'
$noPartner=Read-Moved 'v2-empty'
Assert ($noPartner.RuleVersion -eq 2) 'Explicit rule 2'
$export.UseRuleVersion2=$false
Assert ($empty.PartnerDialogues.Count -eq 0 -and $empty.Narrations.Count -eq 0 -and $empty.Scenes.Count -eq 6) 'Empty optional lists'
$cell = $vm.InteractionText.Current
$cell.Adoption.AdditionalText = @([PromptMatrixStudio.Models.SceneTextDraft]@{EmployeeDialogue='second'; Narration='PRIVATE-old'},[PromptMatrixStudio.Models.SceneTextDraft]@{EmployeeDialogue='third'})
$cell.BeforeSpeech.Adopted = @('before')
$cell.AfterSpeech.Adopted = @('after1','after2','after3')
$cell.AfterSpeech.Drafts[0].Text = 'PRIVATE-draft'
$guest = New-Person 'guest' 'customer'
$guest2 = New-Person 'guest2' 'customer'
$player = New-Person 'player' 'player'
$vm.SelectedCharacter = $first
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
foreach ($person in $guest,$guest2,$player) {
    $vm.PartnerDialogue.SelectedPartner = $person
    $vm.PartnerDialogue.Current.Adopted = @("$($person.Name)-one")
    $vm.PartnerDialogue.Current.Drafts[1].Text = 'PRIVATE-draft'
}
$vm.PartnerDialogue.Current.Adopted = @('p1','p2','p3')
$disabled = $tea.Actions | Where-Object Id -eq 'match_partner'
$disabled.Enabled = $true
$vm.Matrix.SelectedCell = $vm.Matrix.Cells | Where-Object Action -eq $disabled | Select-Object -First 1
$vm.InteractionText.Current.BeforeSpeech.Adopted = @('PRIVATE-disabled')
$vm.PartnerDialogue.Current.Adopted = @('PRIVATE-disabled')
$disabled.Enabled = $false
$second = New-Person 'Bob' 'employee'
$coffee = New-Interaction 'Coffee'
Set-Scenes $second $coffee
$vm.InteractionText.Current.BeforeSpeech.Adopted = @('other-narration')
$vm.PartnerDialogue.SelectedPartner = $guest
$vm.PartnerDialogue.Current.Adopted = @('other-dialogue')
Set-Scenes $second $tea
Set-Scenes $first $coffee
$vm.InteractionList.SelectedInteraction = $tea
$vm.Matrix.SelectedCell = $vm.Matrix.Cells[0]
Assert ($export.TryPrepareInteraction($true)) 'Scoped export'
$single = Read-Moved 'single'
Assert ($single.Scope.Mode -eq 'interaction' -and $single.Scenes.Count -eq 6 -and $single.PartnerDialogues.Count -eq 3 -and $single.Narrations.Count -eq 2) 'Scope and no scene duplication'
Assert ($single.Scenes[0].Variants[2].Dialogue['ja'] -eq 'third' -and $single.Narrations[1].Lines[2]['ja'] -eq 'after3') 'Independent variant counts'
Assert (($single.Characters | Where-Object Id -eq $player.Id).PartnerRole -eq 'player' -and ($single.PartnerDialogues | Where-Object CharacterId -eq $player.Id).Lines[2]['ja'] -eq 'p3') 'Player role and text'
Assert ($export.TryPrepareAll($true)) 'All interactions'
$all = Read-Moved 'all'
Assert ($all.Scope.Mode -eq 'all' -and $all.Scenes.Count -eq 24 -and $all.PartnerDialogues.Count -eq 4 -and $all.Narrations.Count -eq 3) 'All employees and interactions'
Assert-Rejected { param($p) $p.PartnerDialogues.Add($p.PartnerDialogues[0]) } 'Duplicate partner'
Assert-Rejected { param($p) $p.PartnerDialogues[0].CharacterId = $first.Id } 'Wrong speaker'
Assert-Rejected { param($p) $p.Characters[0].PartnerRole = 'customer' } 'Invalid role'
Assert-Rejected { param($p) $p.Narrations[0].CharacterId = 'missing' } 'Dangling narration'
Assert-Rejected { param($p) $p.Narrations.Add($p.Narrations[0]) } 'Duplicate narration'
Assert-Rejected { param($p) $p.Narrations[0].Position = 'unknown' } 'Unknown position'
Assert-Rejected { param($p) $p.Narrations[1].Lines.RemoveAt(1) } 'Two lines'
Assert-Rejected { param($p) $p.PartnerDialogues[0].ActionId = 'disabled' } 'Out of scope'
Assert-Rejected { param($p) $p.Scenes[0].Variants[0].Dialogue['ja'] = ' ' } 'Empty employee'
$preview = $vm.PackagePreview
Assert ($preview.TryLoad((Join-Path $dir 'empty/manifest.json')) -and $preview.Lines.Count -eq 1) 'Employee only'
Assert ($preview.TryLoad((Join-Path $dir 'all/manifest.json'))) 'Open all in preview'
$preview.SelectedPartnerIndex = $preview.Partners.Id.IndexOf($player.Id)
$preview.SelectedVariantIndex = 2
Assert (($preview.Lines.Text -join '/') -eq 'p3/before/third/after3' -and $preview.Lines[0].Speaker -eq 'プレイヤー') 'Player tracks'
$preview.SelectedEmployeeIndex = $preview.Employees.Id.IndexOf($second.Id)
$preview.SelectedVariantIndex = 1
Assert ($preview.Lines.Count -eq 2 -and $preview.Lines[0].Text -eq 'p2' -and $preview.Lines[1].Speaker -eq 'Bob') 'Three partner lines with one employee line'
$preview.SelectedPartnerIndex = $preview.Partners.Id.IndexOf($guest2.Id)
Assert ($preview.Lines[0].Text -eq 'guest2-one' -and $preview.VariantNames.Count -eq 1) 'Switch partner by ID'

if ($RunDirectory) {
    $rows = foreach ($scene in $all.Scenes) {
        $preview.SelectedEmployeeIndex = $preview.Employees.Id.IndexOf($scene.CharacterId)
        $preview.SelectedInteractionIndex = $preview.Interactions.Id.IndexOf($scene.InteractionId)
        $preview.SelectedReactionIndex = $preview.Reactions.Id.IndexOf($scene.ReactionId)
        foreach ($partner in $preview.Partners) {
            $preview.SelectedPartnerIndex = $preview.Partners.Id.IndexOf($partner.Id)
            for ($i = 0; $i -lt $preview.VariantNames.Count; $i++) {
                $preview.SelectedVariantIndex = $i
                $variant = $scene.Variants[$i % $scene.Variants.Count]
                @{
                    character_id=$scene.CharacterId; interaction_type_id=$scene.InteractionId
                    action_id=$scene.ActionId; reaction_id=$scene.ReactionId; partner_id=$partner.Id
                    variant_index=$i; candidate_id=$variant.Id; is_player=$preview.IsPlayer
                    image_sha256=(Get-FileHash (Join-Path $dir "all/$($variant.Image)")).Hash
                    lines=@($preview.Lines | ForEach-Object { @{speaker=$_.Speaker; text=$_.Text} })
                }
            }
        }
    }
}

# Use the same exported cells with a playable action and three partner lines per reaction.
$path = Join-Path $dir 'single/manifest.json'
$data = (Get-Content $path -Raw).Replace('"start"','"match_partner"') | ConvertFrom-Json
$template = $data.partner_dialogues | Where-Object character_id -eq $player.Id
$data.partner_dialogues = foreach ($scene in $data.scenes) {
    $row = $template.PSObject.Copy()
    $row.reaction_id = $scene.reaction_id
    $row
}
$data.features = @(@{feature_id='tea';name='Tea'})
($data.characters | Where-Object character_id -eq $first.Id).feature_ids = @('tea')
($data.characters | Where-Object character_id -eq $player.Id).preferred_feature_ids = @('tea')
$data | ConvertTo-Json -Depth 20 | Set-Content $path
$demo = $vm.DemoPlay
Assert ($demo.TryLoad($path)) "Open v4 $($demo.Message)"
$demo.SelectedCustomer = $demo.Customers | Where-Object Id -eq $player.Id
Assert ($demo.IsPlayer -and !$demo.CanChooseRole -and $demo.MatchingFeatures -eq 'Tea' -and $demo.TryStart()) 'Role and preference'
$action = $demo.AvailableActions[0]
$stamina = $demo.RemainingStamina
$images = Join-Path $dir 'single/images'
Rename-Item -LiteralPath $images -NewName 'temporarily-missing'
try {
    Assert (!$demo.TryPlay($action) -and $demo.TurnCount -eq 0 -and $demo.RemainingStamina -eq $stamina) 'No commit on image failure'
} finally { Rename-Item -LiteralPath (Join-Path $dir 'single/temporarily-missing') -NewName 'images' }
$seen = @{}
$turns = @()
$engine = $demo.GetType().GetField('normalSession',[Reflection.BindingFlags]'Instance,NonPublic').GetValue($demo)
while ($demo.IsPlaying) {
    Assert ($demo.TryPlay($action)) "Play $($demo.Message)"
    $key = $demo.ResultReaction
    $expected = 1 + ($seen[$key] % 3)
    Assert ($demo.ResultLines[0].Text -eq "p$expected" -and $demo.ResultImage) 'Independent per-cell visits'
    $seen[$key]++
    if ($RunDirectory) {
        $turn = $engine.History[$demo.TurnCount - 1]
        $turns += @{
            character_id=$demo.SelectedEmployee.Id; interaction_type_id=$demo.SelectedInteraction.Id
            action_id=$turn.ActionId; reaction_id=$turn.Draw.ReactionId; candidate_id=$demo.ResultCandidateId
            width=$demo.ResultImage.PixelWidth; height=$demo.ResultImage.PixelHeight
            image_sha256=(Get-FileHash -LiteralPath $turn.Asset.ImagePath).Hash
            number=$demo.TurnCount; stamina=$demo.RemainingStamina; roll=$turn.Draw.Roll; seed=$engine.Seed
            end_reason=$turn.End.ToString()
            lines=@($demo.ResultLines | ForEach-Object { @{speaker=$_.Speaker; text=$_.Text} })
        }
    }
    Assert ($demo.AdvanceResult()) 'Advance'
}
Assert (($seen.Values | Measure-Object -Maximum).Maximum -ge 2) 'Repeated reaction'
Assert ($demo.ReplaySession() -and $demo.TryPlay($action) -and $demo.ResultLines[0].Text -eq 'p1') 'Replay resets visits'
$demo.ResetParticipants()
$demo.SelectedCustomer = $demo.Customers | Where-Object Id -eq $guest.Id
Assert (!$demo.IsPlayer -and $demo.MatchingFeatures -eq 'なし' -and $demo.TryStart() -and $demo.TryPlay($action) -and $demo.ResultLines[0].Speaker -ne '客') 'Missing partner omitted'

$guest2.StudioRole = 'employee'
Assert (!$export.TryPrepareInteraction($true) -and $export.InteractionInspection -match '役割不一致') 'Reject invalid speaker before publishing'
$guest2.StudioRole = 'customer'
$cell.Adoption.Dialogue = ' '
Assert (!$export.TryPrepareAll($true) -and $export.AllIssues.Count -eq 1 -and !$export.AllIssues[0].CanEditNarration) 'Missing employee text'
$cell.Adoption.Dialogue = 'restored'
$export.UseIndependentText = $false
Assert (!$export.TryPrepareInteraction($false) -and $export.InteractionInspection -match '版3') 'Legacy requirement unchanged'
if ($RunDirectory) {
    @{rows=$rows; turns=$turns} | ConvertTo-Json -Depth 12 | Set-Content (Join-Path $dir 'wpf.json')
}
# Export real version 4 manifests through the same commands as the UI.
$export.UseIndependentText=$true
$export.UseRuleVersion2=$true
$basic=New-Interaction 'Basic4'
$ids=@('move_directly','match_partner','move_intensely','feint_stop')
foreach ($a in $basic.Actions) { $a.Enabled=$a.Id -in $ids }
Set-Scenes $second $basic
Set-Scenes $first $basic
Assert ($export.TryPrepareInteraction($true)) 'Rule 2 interaction'
$v2=Read-Moved 'v2-single'
Assert ($v2.RuleVersion -eq 2 -and $v2.Scenes.Count -eq 24 -and $v2.Scope.Mode -eq 'interaction') 'Rule 2 full matrix'
Assert ($export.TryPrepareAll($true)) 'Rule 2 all'
$v2all=Read-Moved 'v2-all'
Assert ($v2all.RuleVersion -eq 2 -and $v2all.Scope.Mode -eq 'all') 'Rule 2 all manifest'
foreach ($a in $basic.Actions) { $a.Enabled=$a.Id -eq 'feint_stop' }
Assert ($export.TryPrepareInteraction($true)) 'Rule 2 one action'
$null=Read-Moved 'v2-partial'
foreach ($folder in 'v2-single','v2-all','v2-partial','v2-empty') {
    $manifest=Join-Path $dir "$folder/manifest.json"
    Assert ($preview.TryLoad($manifest) -and $preview.IsIndependent) "Preview $folder"
    Assert ($demo.TryLoad($manifest) -and $demo.IsRuleV2) "Load $folder"
    if ($folder -eq 'v2-empty') {
        Assert (!$demo.Customers.Count -and !$demo.AvailableActions.Count) 'No customer or basic action'
    } else {
        $demo.SelectedInteraction=$demo.Interactions | Where-Object Id -eq $basic.Id
        $expected=if ($folder -eq 'v2-partial') { 'feint_stop' } else { ($ids | Sort-Object) -join ',' }
        Assert ((($demo.AvailableActions.Id | Sort-Object) -join ',') -eq $expected) "Actions $folder"
        Assert ($demo.SelectionStatus -match 'ルール版2') "Rule summary $folder"
    }
    if ($folder -eq 'v2-empty') {
        Assert (!$demo.CanStart -and !$demo.TryStart()) 'No playable partner'
    } else {
        Assert ($demo.CanStart -and $demo.TryStart() -and $demo.RemainingStamina -eq 8) "WPF rule 2 start $folder"
        Assert ($demo.FinishSession() -and $demo.Rule2State.End -eq 'Cancelled') "Cancel $folder"
    }
}
$raw=Get-Content (Join-Path $dir 'v2-single/manifest.json') -Raw
$zero=Join-Path $dir 'v4-zero'
Copy-Item -LiteralPath (Join-Path $dir 'v2-single') -Destination $zero -Recurse
$zeroPath=Join-Path $zero 'manifest.json'
($raw -replace '"rule_version"\s*:\s*2','"rule_version":0') | Set-Content $zeroPath
Assert ($demo.TryLoad($zeroPath) -and !$demo.IsRuleV2 -and $demo.CanStart -and $demo.AvailableActions.Count -eq 2) 'Explicit zero remains rule 1'
$invalid=@{one='1'; unknown='99'; quoted='"2"'; fraction='2.5'; nullValue='null'; duplicate='2,"rule_version":2'}
foreach ($key in $invalid.Keys) {
    $dest=Join-Path $dir "v2-bad-$key"
    Copy-Item -LiteralPath (Join-Path $dir 'v2-single') -Destination $dest -Recurse
    $file=Join-Path $dest 'manifest.json'
    ($raw -replace '"rule_version"\s*:\s*2',('"rule_version":'+$invalid[$key])) | Set-Content $file
    Assert (!$demo.TryLoad($file) -and !$demo.AvailableActions.Count) "Reject $key"
}
$broken=Join-Path $dir 'v2-bad-cell'
Copy-Item -LiteralPath (Join-Path $dir 'v2-single') -Destination $broken -Recurse
$data=$raw | ConvertFrom-Json
$data.scenes=$data.scenes[1..23]
$data.scope.cells=$data.scope.cells[1..23]
$data | ConvertTo-Json -Depth 20 | Set-Content (Join-Path $broken 'manifest.json')
Assert (!$demo.TryLoad((Join-Path $broken 'manifest.json'))) 'Reject incomplete matrix'
Assert ($demo.TryLoad($path) -and !$demo.IsRuleV2 -and $demo.CanStart) 'Return to legacy v4'
. (Join-Path $PSScriptRoot 'VerifySpecialExport.ps1')
'Independent export, special assets and rule 2 checks passed'
