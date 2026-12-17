#requires -Version 7.0
# Stage 7-D-2/3. Use -Reactions for seeded draws. No package, game process or save files.
[CmdletBinding()]
param(
    [string]$Actions = 'move_directly,match_partner,move_intensely,move_intensely,feint_stop',
    [ValidateRange(1,10000)][int]$Stamina = 8,
    [ValidateRange(1,10000)][int]$TurnLimit = 5,
    [ValidateRange(0,100)][int]$Intimacy = 0,
    [ValidateRange(0,100)][int]$Excitement = 0,
    [ValidateRange(0,100)][int]$Burden = 0,
    [switch]$AllowOverspend,
    [switch]$Reactions,
    [switch]$Affinity,
    [uint32]$Seed = 1077,
    [ValidateSet('Table','Json','Object')][string]$OutputFormat = 'Table'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (!$Reactions -and ($Affinity -or $PSBoundParameters.ContainsKey('Seed'))) {
    throw '相性・乱数の指定には -Reactions が必要です。'
}
if ($Reactions) { . (Join-Path $PSScriptRoot 'NormalPlayV2Reactions.ps1') }
$lastAction = $previousAction = $lastReaction = $null
$currentSeed = $Seed
$effects = @{
    move_directly  = @{ Name='素直に動かす'; Cost=1; Intimacy=10; Excitement=15; Burden=5 }
    match_partner  = @{ Name='相手に合わせる'; Cost=1; Intimacy=20; Excitement=5; Burden=-15 }
    move_intensely = @{ Name='激しく動かす'; Cost=2; Intimacy=5; Excitement=30; Burden=20 }
    feint_stop     = @{ Name='フェイント・急にやめる'; Cost=1; Intimacy=5; Excitement=15; Burden=5 }
}
$ids = @($Actions.Split(',') | ForEach-Object { $_.Trim() })
foreach ($id in $ids) {
    if ($id -cnotin $effects.Keys) { throw "未対応の行動ID「$id」。基本4行動をカンマで区切ってください。" }
}

$initial = [pscustomobject]@{ Stamina=$Stamina; Intimacy=$Intimacy; Excitement=$Excitement; Burden=$Burden }
$state = $initial
$stop = 'SequenceComplete'
$remaining = $TurnLimit
$turns = @(
    foreach ($id in $ids) {
        $effect = $effects[$id]
        if (!$AllowOverspend -and $state.Stamina -lt $effect.Cost) {
            $stop = 'InsufficientStamina'
            break
        }
        $before = $state
        $draw = $null
        $bonus = @{ Intimacy=0; Excitement=0; Burden=0 }
        if ($Reactions) {
            $distribution = Get-TrialWeights $id $before $Affinity.IsPresent $lastAction $previousAction $lastReaction
            $draw = Get-TrialDraw $distribution $currentSeed
            $currentSeed = $draw.NextSeed
            $bonus = $draw.Effect
            $previousAction = $lastAction
            $lastAction = $id
            $lastReaction = $draw.Reaction
        }
        $state = [pscustomobject]@{
            Stamina = [Math]::Max(0, $before.Stamina - $effect.Cost)
            Intimacy = [Math]::Clamp(($before.Intimacy + $effect.Intimacy + $bonus.Intimacy), 0, 100)
            Excitement = [Math]::Clamp(($before.Excitement + $effect.Excitement + $bonus.Excitement), 0, 100)
            Burden = [Math]::Clamp(($before.Burden + $effect.Burden + $bonus.Burden), 0, 100)
        }
        $StaminaSpent = $before.Stamina - $state.Stamina
        [pscustomobject]@{
            Draw=$draw; Action=$id; Name=$effect.Name; Cost=$effect.Cost; Before=$before; After=$state
            Delta=[pscustomobject]@{
                Stamina=-$StaminaSpent
                Intimacy=$state.Intimacy - $before.Intimacy
                Excitement=$state.Excitement - $before.Excitement
                Burden=$state.Burden - $before.Burden
            }
        }
        if ($lastReaction -eq 'down') { $stop = 'Down'; break }
        if ($state.Stamina -eq 0) { $stop = 'Stamina'; break }
        $remaining--
        if ($remaining -eq 0) { $stop = 'TurnLimit'; break }
    }
)
$report = [pscustomobject]@{
    Model=$(if ($Reactions) { '7-D-3' } else { '7-D-2' })
    Affinity=$Affinity.IsPresent; InitialSeed=$Seed; FinalSeed=$currentSeed
    TurnLimit=$TurnLimit; AllowOverspend=$AllowOverspend.IsPresent
    Initial=$initial; Turns=$turns; Final=$state; Stop=$stop
    Unplayed=@($ids | Select-Object -Skip $turns.Count)
}
if ($OutputFormat -eq 'Object') { return $report }
if ($OutputFormat -eq 'Json') { return ($report | ConvertTo-Json -Depth 6) }

if ($Reactions) { "版2試算　6反応　seed $Seed　相性一致 $($Affinity.IsPresent)" }
else { '版2試算　基本効果のみ（反応補正なし）' }
$timingLabels = @{
    None='—'; Prepared='好機'; Repeated='連続'; Unprepared='準備なし'; Blocked='条件不足'
}
$number = 0
$turns | ForEach-Object {
    [pscustomobject]@{
        手 = ++$number
        行動 = $_.Name
        反応 = if ($Reactions) { $_.Draw.Effect.Name } else { '—' }
        タイミング = if ($Reactions) { $timingLabels[$_.Draw.Timing] } else { '—' }
        消費設定 = $_.Cost
        体力 = "$($_.Before.Stamina) → $($_.After.Stamina)"
        親密度 = "$($_.Before.Intimacy) → $($_.After.Intimacy)"
        高揚度 = "$($_.Before.Excitement) → $($_.After.Excitement)"
        負担度 = "$($_.Before.Burden) → $($_.After.Burden)"
    }
} | Format-Table -AutoSize
$reason = @{
    Down='ダウンで中断'
    SequenceComplete='指定した行動列の末尾'; Stamina='体力切れ'
    TurnLimit='手数上限'; InsufficientStamina='体力不足で指定行動を保留'
}
"$($turns.Count)/$TurnLimit 手　$($reason[$stop])　残り体力 $($state.Stamina)"
if ($report.Unplayed.Count) { "未実行　$($report.Unplayed -join ', ')" }
