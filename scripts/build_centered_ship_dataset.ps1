param(
    [string]$SourceRoot = "D:\WarShip_Rating\datasets\raw\12.05_gemi_dataset",
    [string]$OutputRoot = "D:\WarShip_Rating\datasets\processed\ship_400_centered_final",
    [string]$SelectedRoot = "D:\WarShip_Rating\datasets\raw\ship_400_selected_original",
    [int]$PerPrefix = 100,
    [double]$TargetRatio = 0.75
)

Add-Type -AssemblyName System.Drawing

$ErrorActionPreference = "Stop"

$imageExts = @(".jpg", ".jpeg", ".png", ".bmp", ".webp")
$prefixes = @("ship_0", "ship_1", "ship_2", "ship_3")
$sourceImages = Join-Path $SourceRoot "images"
$sourceLabels = Join-Path $SourceRoot "labels"

function Get-NaturalParts([string]$text) {
    return [regex]::Split($text.ToLowerInvariant(), "(\d+)") | ForEach-Object {
        if ($_ -match "^\d+$") { "{0:D12}" -f [int64]$_ } else { $_ }
    }
}

function Clamp-Double([double]$value, [double]$min, [double]$max) {
    if ($value -lt $min) { return $min }
    if ($value -gt $max) { return $max }
    return $value
}

function Ensure-CleanDir([string]$path) {
    if (Test-Path -LiteralPath $path) {
        $resolved = (Resolve-Path -LiteralPath $path).Path
        if (-not $resolved.StartsWith("D:\WarShip_Rating", [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to clear directory outside workspace: $resolved"
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
    New-Item -ItemType Directory -Path $path -Force | Out-Null
}

function Copy-Yaml([string]$destinationRoot) {
    $yamlPath = Join-Path $SourceRoot "data.yaml"
    $names = @()
    if (Test-Path -LiteralPath $yamlPath) {
        $lines = Get-Content -LiteralPath $yamlPath -Encoding UTF8
        $inNames = $false
        foreach ($line in $lines) {
            if ($line -match "^\s*names\s*:") {
                $inNames = $true
                continue
            }
            if ($inNames -and $line -match "^\s*\d+\s*:") {
                $names += $line.TrimEnd()
            }
        }
    }
    if ($names.Count -eq 0) {
        $names = @("  0: hucumBot", "  1: Firkateyn", "  2: Muhrip", "  3: UcakGemisi")
    }

    $content = @("path: $destinationRoot", "train: images/train", "val: images/valid", "nc: 4", "names:") + $names
    Set-Content -LiteralPath (Join-Path $destinationRoot "data.yaml") -Value $content -Encoding UTF8
}

Ensure-CleanDir $SelectedRoot
Ensure-CleanDir $OutputRoot

foreach ($split in @("train", "valid")) {
    New-Item -ItemType Directory -Path (Join-Path $OutputRoot "images\$split") -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $OutputRoot "labels\$split") -Force | Out-Null
}
New-Item -ItemType Directory -Path (Join-Path $SelectedRoot "images") -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $SelectedRoot "labels") -Force | Out-Null

$selected = New-Object System.Collections.Generic.List[object]
$missingLabels = New-Object System.Collections.Generic.List[string]

foreach ($prefix in $prefixes) {
    $files = Get-ChildItem -LiteralPath $sourceImages -File |
        Where-Object { $imageExts -contains $_.Extension.ToLowerInvariant() -and $_.BaseName.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase) } |
        Sort-Object @{ Expression = { (Get-NaturalParts $_.BaseName) -join "" } } |
        Select-Object -First $PerPrefix

    if ($files.Count -lt $PerPrefix) {
        throw "Found only $($files.Count) images for $prefix; expected $PerPrefix."
    }

    foreach ($file in $files) {
        $label = Join-Path $sourceLabels ($file.BaseName + ".txt")
        if (-not (Test-Path -LiteralPath $label)) {
            $missingLabels.Add($file.Name)
            continue
        }
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $SelectedRoot "images\$($file.Name)") -Force
        Copy-Item -LiteralPath $label -Destination (Join-Path $SelectedRoot "labels\$($file.BaseName).txt") -Force
        $selected.Add([pscustomobject]@{ Image = $file.FullName; Label = $label; Name = $file.Name; BaseName = $file.BaseName; Prefix = $prefix })
    }
}

if ($missingLabels.Count -gt 0) {
    throw "Missing labels for: $($missingLabels -join ', ')"
}

$stats = [ordered]@{
    selected = $selected.Count
    train = 0
    valid = 0
    cropped = 0
    full_image_fallback = 0
}

for ($i = 0; $i -lt $selected.Count; $i++) {
    $item = $selected[$i]
    $indexWithinPrefix = $i % $PerPrefix
    $split = if ($indexWithinPrefix -lt [int]($PerPrefix * 0.8)) { "train" } else { "valid" }

    $img = [System.Drawing.Image]::FromFile($item.Image)
    try {
        $width = [double]$img.Width
        $height = [double]$img.Height
        $rawLines = Get-Content -LiteralPath $item.Label -Encoding UTF8 | Where-Object { $_.Trim().Length -gt 0 }
        $boxes = @()

        foreach ($line in $rawLines) {
            $parts = $line.Trim() -split "\s+"
            if ($parts.Count -lt 5) { continue }
            $cls = $parts[0]
            $xc = [double]::Parse($parts[1], [System.Globalization.CultureInfo]::InvariantCulture) * $width
            $yc = [double]::Parse($parts[2], [System.Globalization.CultureInfo]::InvariantCulture) * $height
            $bw = [double]::Parse($parts[3], [System.Globalization.CultureInfo]::InvariantCulture) * $width
            $bh = [double]::Parse($parts[4], [System.Globalization.CultureInfo]::InvariantCulture) * $height
            $boxes += [pscustomobject]@{
                Class = $cls
                X1 = $xc - ($bw / 2.0)
                Y1 = $yc - ($bh / 2.0)
                X2 = $xc + ($bw / 2.0)
                Y2 = $yc + ($bh / 2.0)
            }
        }

        if ($boxes.Count -eq 0) {
            $cropX = 0.0; $cropY = 0.0; $cropW = $width; $cropH = $height
            $stats.full_image_fallback++
        } else {
            $minX = ($boxes | Measure-Object -Property X1 -Minimum).Minimum
            $minY = ($boxes | Measure-Object -Property Y1 -Minimum).Minimum
            $maxX = ($boxes | Measure-Object -Property X2 -Maximum).Maximum
            $maxY = ($boxes | Measure-Object -Property Y2 -Maximum).Maximum
            $objW = [math]::Max(1.0, $maxX - $minX)
            $objH = [math]::Max(1.0, $maxY - $minY)
            $centerX = ($minX + $maxX) / 2.0
            $centerY = ($minY + $maxY) / 2.0
            $cropW = [math]::Min($width, [math]::Ceiling($objW / $TargetRatio))
            $cropH = [math]::Min($height, [math]::Ceiling($objH / $TargetRatio))
            $cropX = Clamp-Double ($centerX - ($cropW / 2.0)) 0.0 ($width - $cropW)
            $cropY = Clamp-Double ($centerY - ($cropH / 2.0)) 0.0 ($height - $cropH)
        }

        $rect = New-Object System.Drawing.Rectangle ([int][math]::Round($cropX)), ([int][math]::Round($cropY)), ([int][math]::Max(1, [math]::Round($cropW))), ([int][math]::Max(1, [math]::Round($cropH)))
        if ($rect.Right -gt $img.Width) { $rect.X = $img.Width - $rect.Width }
        if ($rect.Bottom -gt $img.Height) { $rect.Y = $img.Height - $rect.Height }

        $bitmap = New-Object System.Drawing.Bitmap $rect.Width, $rect.Height
        try {
            $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.DrawImage($img, 0, 0, $rect, [System.Drawing.GraphicsUnit]::Pixel)
            } finally {
                $graphics.Dispose()
            }

            $outImage = Join-Path $OutputRoot "images\$split\$($item.Name)"
            $bitmap.Save($outImage, $img.RawFormat)
        } finally {
            $bitmap.Dispose()
        }

        $newLines = @()
        foreach ($box in $boxes) {
            $nx1 = Clamp-Double ($box.X1 - $rect.X) 0.0 $rect.Width
            $ny1 = Clamp-Double ($box.Y1 - $rect.Y) 0.0 $rect.Height
            $nx2 = Clamp-Double ($box.X2 - $rect.X) 0.0 $rect.Width
            $ny2 = Clamp-Double ($box.Y2 - $rect.Y) 0.0 $rect.Height
            if (($nx2 - $nx1) -le 1.0 -or ($ny2 - $ny1) -le 1.0) { continue }
            $newXc = (($nx1 + $nx2) / 2.0) / $rect.Width
            $newYc = (($ny1 + $ny2) / 2.0) / $rect.Height
            $newW = ($nx2 - $nx1) / $rect.Width
            $newH = ($ny2 - $ny1) / $rect.Height
            $newLines += ("{0} {1:F6} {2:F6} {3:F6} {4:F6}" -f $box.Class, $newXc, $newYc, $newW, $newH).Replace(",", ".")
        }

        Set-Content -LiteralPath (Join-Path $OutputRoot "labels\$split\$($item.BaseName).txt") -Value $newLines -Encoding ASCII
        $stats[$split]++
        $stats.cropped++
    } finally {
        $img.Dispose()
    }
}

Copy-Yaml $OutputRoot
Copy-Yaml $SelectedRoot

$stats | ConvertTo-Json
