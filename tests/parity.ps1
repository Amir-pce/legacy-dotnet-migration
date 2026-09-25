<#
    Parity check for the migration.

    Calls the same route on the legacy application directly and through the modern front
    door, and compares the responses. A migrated route has to be indistinguishable from
    the one it replaced — that is the condition that lets routes move one at a time
    instead of all at once.

    Run both applications first, then:
        powershell -File tests/parity.ps1
#>

[CmdletBinding()]
param(
    [string]$Legacy = 'http://localhost:5301',
    [string]$Modern = 'http://localhost:5212'
)

$ErrorActionPreference = 'Stop'

$routes = @(
    '/api/products',
    '/api/products?category=Sensors',
    '/api/products/1',
    '/api/products/3',
    '/api/products/999',
    '/api/categories',
    '/api/stock/low',
    '/api/stock/low?threshold=50'
)

function Get-Response {
    param([string]$Url)

    try {
        $r = Invoke-WebRequest $Url -UseBasicParsing -TimeoutSec 15
        return [pscustomobject]@{
            Status = [int]$r.StatusCode
            Body   = $r.Content
            By     = [string]$r.Headers['X-Served-By']
        }
    }
    catch {
        $response = $_.Exception.Response
        if (-not $response) { throw }

        $body = ''
        $stream = $response.GetResponseStream()
        if ($stream) { $body = (New-Object IO.StreamReader($stream)).ReadToEnd() }

        return [pscustomobject]@{
            Status = [int]$response.StatusCode
            Body   = $body
            By     = [string]$response.Headers['X-Served-By']
        }
    }
}

# Property order is an implementation detail of each serialiser; the values are not.
# Comparing re-serialised objects rather than raw text keeps the check on what matters.
function Normalise {
    param([string]$Body)

    if ([string]::IsNullOrWhiteSpace($Body)) { return '' }

    try {
        $parsed = $Body | ConvertFrom-Json
        return ($parsed | ConvertTo-Json -Depth 12 -Compress)
    }
    catch {
        return $Body.Trim()
    }
}

$results = @()

foreach ($route in $routes) {
    $old = Get-Response "$Legacy$route"
    $new = Get-Response "$Modern$route"

    $sameStatus = $old.Status -eq $new.Status
    $sameBody = (Normalise $old.Body) -eq (Normalise $new.Body)

    if ($sameStatus -and $sameBody) { $verdict = 'PASS' } else { $verdict = 'FAIL' }

    if ($new.By -eq 'modern-net10') { $where = 'migrated' } else { $where = 'proxied' }

    $results += [pscustomobject]@{
        Result = $verdict
        Route  = $route
        Served = $where
        Status = "$($old.Status) / $($new.Status)"
        Body   = $(if ($sameBody) { 'identical' } else { 'DIFFERS' })
    }
}

$results | Format-Table Result, Route, Served, Status, Body -AutoSize | Out-String -Width 110 | Write-Output

$failed = @($results | Where-Object Result -eq 'FAIL').Count
$passed = $results.Count - $failed

Write-Output "$passed identical, $failed differing"
if ($failed -gt 0) { exit 1 } else { exit 0 }
