$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo ('TestResults/Roles-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $dir | Out-Null
Add-Type -AssemblyName WindowsBase,PresentationFramework
Add-Type -Path (Join-Path $repo 'PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll')
function Assert($ok, $label) { if (!$ok) { throw "$label $($vm.Message)" } }
$path = Join-Path $dir 'characters.json'
[IO.File]::WriteAllText($path, '[{"Id":"old","Name":"Old","CharacterType":"customer_or_player","Voice":"old voice"}]')
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
$window = [PromptMatrixStudio.Views.MainWindow]::new($vm)
$box = $window.FindName('CharacterRoleBox')
function Update-Bindings {
    $window.Dispatcher.Invoke([Action]{}, [Windows.Threading.DispatcherPriority]::Background)
}
Update-Bindings
Assert ($box.SelectedValue -eq 'customer_or_player' -and $box.SelectedItem.Value -match '未設定') 'Legacy selection'
$vm.FeatureList.AddFeature.Execute($null)
$feature = $vm.FeatureList.SelectedFeature
$feature.Name = 'Friendly'
$vm.SelectedCharacter.PreferredFeatureIds.Add($feature.Id)
$roles = 'employee','customer','player','customer','player'
for ($i=0; $i -lt $roles.Count; $i++) {
    $vm.AddCharacter.Execute($null)
    Update-Bindings
    $c = $vm.SelectedCharacter
    Assert ($box.SelectedValue -eq 'employee') 'Default'
    $box.SelectedValue = $roles[$i]
    Update-Bindings
    Assert ($c.StudioRole -eq $roles[$i]) 'Role binding'
    $c.Name = "Name$i"
    $c.Description = "Personality$i"
    $c.Voice = "Voice$i"
    if ($i -in 1,4) { $vm.FeatureChoices[0].Preferred = $true }
}
Assert ($vm.TrySave()) 'Save'
$window.Close()
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
Assert ($vm.Characters.Count -eq 6 -and $vm.SelectedCharacter.StudioRole -eq 'customer_or_player') 'Legacy preserved'
for ($i=0; $i -lt $roles.Count; $i++) {
    $c = $vm.Characters[$i+1]
    Assert ($c.StudioRole -eq $roles[$i] -and $c.Description -eq "Personality$i" -and $c.Voice -eq "Voice$i") "Profile $i"
    Assert (($c.PreferredFeatureIds -contains $feature.Id) -eq ($i -in 1,4)) "Preferences $i"
    if ($i) { Assert ($c.CharacterType -eq 'customer_or_player') 'Existing package type' }
}
$vm.SelectedCharacter.StudioRole = 'player'
Assert ($vm.TrySave()) 'Assign legacy role'
$vm = [PromptMatrixStudio.ViewModels.MainWindowModel]::new($path)
$c = $vm.SelectedCharacter
Assert ($c.Id -eq 'old' -and $c.StudioRole -eq 'player' -and $c.Voice -eq 'old voice' -and $c.PreferredFeatureIds.Contains($feature.Id)) 'Legacy identity'
'Character role checks passed'
