# Mechanical UI migration: pairs of From/To DatePickers -> DateRangePicker
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '..\src\AlMuhasib.UI'
$xmlnsLine = 'xmlns:controls="clr-namespace:AlMuhasib.UI.Controls"'

$pairs = @{
    'DateFrom'           = 'DateTo'
    'FilterFromDate'     = 'FilterToDate'
    'CashBoxFromDate'    = 'CashBoxToDate'
    'BankFromDate'       = 'BankToDate'
    'TransferFromDate'   = 'TransferToDate'
    'CheckInFrom'        = 'CheckInTo'
    'CheckOutFrom'       = 'CheckOutTo'
}

$excludeFiles = @(
    'HotelRatePlansView.xaml',
    'CustomsDailyReportView.xaml'
)

$rx = [regex]::new(@'
(?xs)
(?<indent>[ \t]*)<DatePicker
(?<a1>(?:[^>]|\n)*?)
SelectedDate="(?<bind1>\{Binding[^"]+\})"
(?<a2>(?:[^>]|\n)*?)
/>
(?<ws>\s*)
(?<indent2>[ \t]*)<DatePicker
(?<b1>(?:[^>]|\n)*?)
SelectedDate="(?<bind2>\{Binding[^"]+\})"
(?<b2>(?:[^>]|\n)*?)
/>
'@)

function Get-Attr([string]$block, [string]$name) {
    $m = [regex]::Match($block, ('(?is)\b{0}\s*=\s*"([^"]*)"' -f [regex]::Escape($name)))
    if ($m.Success) { return $m.Groups[1].Value }
    return $null
}

function Parse-Binding([string]$bind) {
    # {Binding Prop} or {Binding Prop, RelativeSource=...}
    $m = [regex]::Match($bind, '^\{Binding\s+(?<prop>\w+)(?<extra>.*)\}$')
    if (-not $m.Success) { return $null }
    return [PSCustomObject]@{
        Prop  = $m.Groups['prop'].Value
        Extra = $m.Groups['extra'].Value
    }
}

function Ensure-ControlsXmlns([string]$content) {
    if ($content -match 'xmlns:controls\s*=') { return $content }
    return [regex]::Replace(
        $content,
        'xmlns="http://schemas\.microsoft\.com/winfx/2006/xaml/presentation"',
        "`$0`r`n             $xmlnsLine",
        1)
}

function Build-Binding([string]$prop, [string]$extra) {
    $extra = $extra.Trim()
    if ([string]::IsNullOrWhiteSpace($extra)) {
        return "{Binding $prop, Mode=TwoWay}"
    }
    if ($extra -notmatch 'Mode\s*=') {
        if (-not $extra.StartsWith(',')) { $extra = ", $extra" }
        $extra = "$extra, Mode=TwoWay"
    }
    return "{Binding $prop$extra}"
}

$changedFiles = New-Object System.Collections.Generic.List[string]
$replaceCount = 0

$files = Get-ChildItem -Path $root -Recurse -Filter '*.xaml' | Where-Object {
    $_.FullName -notmatch '\\obj\\' -and
    ($excludeFiles -notcontains $_.Name)
}

foreach ($file in $files) {
    $content = [IO.File]::ReadAllText($file.FullName)
    $matchList = @($rx.Matches($content))
    if ($matchList.Count -eq 0) { continue }

    $newContent = $content
    $fileReps = 0
    for ($i = $matchList.Count - 1; $i -ge 0; $i--) {
        $m = $matchList[$i]
        $b1 = Parse-Binding $m.Groups['bind1'].Value
        $b2 = Parse-Binding $m.Groups['bind2'].Value
        if ($null -eq $b1 -or $null -eq $b2) { continue }
        if (-not $pairs.ContainsKey($b1.Prop) -or $pairs[$b1.Prop] -ne $b2.Prop) { continue }

        $attrs = $m.Groups['a1'].Value + $m.Groups['a2'].Value
        $attrsTo = $m.Groups['b1'].Value + $m.Groups['b2'].Value
        $gridCol = Get-Attr $attrs 'Grid.Column'
        $gridRow = Get-Attr $attrs 'Grid.Row'
        $margin = Get-Attr $attrs 'Margin'
        if (-not $margin) { $margin = Get-Attr $attrsTo 'Margin' }
        if (-not $margin) { $margin = '0,0,12,0' }

        $fromBind = Build-Binding $b1.Prop $b1.Extra
        $toBind = Build-Binding $b2.Prop $b2.Extra
        $indent = $m.Groups['indent'].Value

        $replacement = "$indent<controls:DateRangePicker"
        if ($gridCol) { $replacement += " Grid.Column=`"$gridCol`"" }
        if ($gridRow) { $replacement += " Grid.Row=`"$gridRow`"" }
        $replacement += " DateFrom=`"$fromBind`" DateTo=`"$toBind`" Width=`"280`" VerticalAlignment=`"Center`" Margin=`"$margin`"/>"

        $newContent = $newContent.Remove($m.Index, $m.Length).Insert($m.Index, $replacement)
        $fileReps++
        $replaceCount++
    }

    if ($fileReps -gt 0) {
        $newContent = Ensure-ControlsXmlns $newContent
        [IO.File]::WriteAllText($file.FullName, $newContent)
        $changedFiles.Add("$($file.Name): $fileReps")
    }
}

Write-Host "Replacements: $replaceCount"
Write-Host "Files changed: $($changedFiles.Count)"
$changedFiles | ForEach-Object { Write-Host " - $_" }
