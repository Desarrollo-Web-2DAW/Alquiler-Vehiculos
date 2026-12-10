param(
    [Parameter(Mandatory = $true)]
    [string]$SummaryPath
)

$ErrorActionPreference = "Stop"
[xml]$summary = Get-Content -LiteralPath $SummaryPath -Raw
[long]$covered = $summary.CoverageReport.Summary.Coveredlines
[long]$total = $summary.CoverageReport.Summary.Coverablelines

if ($total -le 0 -or $covered -lt 0 -or $covered -gt $total) {
    throw "Informe de cobertura vacio o invalido: $SummaryPath"
}

# Comparar las lineas exactas: 79,99 % no puede aprobar por redondeo.
if ($covered * 100 -lt $total * 80) {
    throw "Cobertura insuficiente: $covered/$total lineas. Se exige al menos el 80 %."
}

Write-Host ("Cobertura de lineas: {0:N2} % ({1}/{2}). Minimo estricto del 80 % cumplido." -f (100.0 * $covered / $total), $covered, $total)
