# Draws one big badge for the README as SVG: a gray label and a colored value, both in capitals.
# The repository draws its badges itself, so the README needs no other service than GitHub.
[CmdletBinding(DefaultParameterSetName = 'Value')]
param(
    [Parameter(Mandatory)] [string] $Label,
    [Parameter(Mandatory, ParameterSetName = 'Value')] [string] $Value,
    # A number such as downloads, shown short: 1234 as 1.2K.
    [Parameter(Mandatory, ParameterSetName = 'Count')] [long] $Count,
    [Parameter(Mandatory)] [ValidatePattern('^[0-9a-fA-F]{6}$')] [string] $Color,
    [Parameter(Mandatory)] [string] $Path
)
$ErrorActionPreference = 'Stop'
$culture = [Globalization.CultureInfo]::InvariantCulture

# Widths of Verdana at 10 px, so that a badge is as wide on every computer. Any other character counts as wide as W.
$regular = @{
    A = 6.84; B = 6.86; C = 6.98; D = 7.71; E = 6.32; F = 5.75; G = 7.75; H = 7.51; I = 4.21; J = 4.55; K = 6.93; L = 5.57; M = 8.43
    N = 7.48; O = 7.87; P = 6.03; Q = 7.87; R = 6.95; S = 6.84; T = 6.16; U = 7.32; V = 6.84; W = 9.89; X = 6.85; Y = 6.15; Z = 6.85
    '0' = 6.36; '1' = 6.36; '2' = 6.36; '3' = 6.36; '4' = 6.36; '5' = 6.36; '6' = 6.36; '7' = 6.36; '8' = 6.36; '9' = 6.36
    ' ' = 3.52; '.' = 3.64; ',' = 3.64; '%' = 10.76; '-' = 4.54; '+' = 8.18; ':' = 4.54; '/' = 4.54; '#' = 8.18
}
$bold = @{
    A = 7.76; B = 7.62; C = 7.24; D = 8.3; E = 6.83; F = 6.5; G = 8.11; H = 8.37; I = 5.46; J = 5.55; K = 7.71; L = 6.37; M = 9.48
    N = 8.47; O = 8.5; P = 7.33; Q = 8.5; R = 7.82; S = 7.1; T = 6.82; U = 8.12; V = 7.64; W = 11.28; X = 7.64; Y = 7.37; Z = 6.92
    '0' = 7.11; '1' = 7.11; '2' = 7.11; '3' = 7.11; '4' = 7.11; '5' = 7.11; '6' = 7.11; '7' = 7.11; '8' = 7.11; '9' = 7.11
    ' ' = 3.42; '.' = 3.61; ',' = 3.61; '%' = 12.72; '-' = 4.8; '+' = 8.67; ':' = 4.02; '/' = 6.89; '#' = 8.67
}
$spacing = 1.25   # between letters
$padding = 10     # on both sides of a text, so narrow that the badges of the README fit into one row

function Format-Count([long] $Number) {
    if ($Number -lt 1000) { return $Number.ToString($culture) }
    $amount = [double] $Number
    foreach ($suffix in 'K', 'M', 'G', 'T') {
        $amount /= 1000
        $shown = if ($amount -lt 9.95) { [math]::Round($amount, 1, 'AwayFromZero') } else { [math]::Round($amount, 0, 'AwayFromZero') }
        if ($shown -lt 1000) { return $shown.ToString('0.#', $culture) + $suffix }
    }
    $shown.ToString('0', $culture) + 'T'
}

function Measure-Text([string] $Text, [hashtable] $Widths) {
    $sum = 0.0
    foreach ($char in $Text.ToCharArray()) {
        $width = $Widths[[string] $char]
        $sum += if ($null -eq $width) { $Widths['W'] } else { $width }
    }
    $sum + $spacing * [math]::Max(0, $Text.Length - 1)
}

function Format-Number([double] $Number) { $Number.ToString('0.##', $culture) }

if ($PSCmdlet.ParameterSetName -eq 'Count') { $Value = Format-Count $Count }
$labelText, $valueText = $Label.ToUpperInvariant(), $Value.ToUpperInvariant()
$labelLength, $valueLength = (Measure-Text $labelText $regular), (Measure-Text $valueText $bold)
$labelWidth, $valueWidth = [math]::Ceiling($labelLength + 2 * $padding), [math]::Ceiling($valueLength + 2 * $padding)
$width = $labelWidth + $valueWidth
$name = [Security.SecurityElement]::Escape("${Label}: $Value")

$svg = @"
<svg xmlns="http://www.w3.org/2000/svg" width="$width" height="28" role="img" aria-label="$name">
  <title>$name</title>
  <rect width="$labelWidth" height="28" fill="#555b65"/>
  <rect x="$labelWidth" width="$valueWidth" height="28" fill="#$($Color.ToLowerInvariant())"/>
  <g fill="#fff" text-anchor="middle" font-family="Verdana,Geneva,DejaVu Sans,sans-serif" font-size="10" text-rendering="geometricPrecision">
    <text x="$(Format-Number ($labelWidth / 2))" y="18" textLength="$(Format-Number $labelLength)">$([Security.SecurityElement]::Escape($labelText))</text>
    <text x="$(Format-Number ($labelWidth + $valueWidth / 2))" y="18" textLength="$(Format-Number $valueLength)" font-weight="bold">$([Security.SecurityElement]::Escape($valueText))</text>
  </g>
</svg>
"@
[IO.File]::WriteAllText($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path), $svg + "`n", [Text.UTF8Encoding]::new($false))
