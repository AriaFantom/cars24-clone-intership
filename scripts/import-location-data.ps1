param(
    [Parameter(Mandatory = $true)][ValidateSet('cities', 'facilities')][string]$Type,
    [Parameter(Mandatory = $true)][string]$SourcePath,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $SourcePath).Path
$root = Split-Path -Parent $PSScriptRoot
$catalogPath = Join-Path $root 'Locations\cities.v1.json'
$cityCatalog = Get-Content -Raw -LiteralPath $catalogPath | ConvertFrom-Json
$cityIds = @($cityCatalog.cities | ForEach-Object { $_.id })
$document = Get-Content -Raw -LiteralPath $source | ConvertFrom-Json

if ($Type -eq 'cities') {
    if (-not $document.version -or -not $document.cities -or $document.cities.Count -eq 0) {
        throw 'City data must contain a version and at least one city.'
    }
    $duplicates = $document.cities | Group-Object id | Where-Object Count -gt 1
    if ($duplicates) { throw "Duplicate city IDs: $($duplicates.Name -join ', ')" }
    foreach ($city in $document.cities) {
        if (-not $city.id -or -not $city.name -or -not $city.pricingRegionId -or $city.boundary.Count -lt 4) {
            throw "Incomplete city record: $($city.id)"
        }
    }
    $destination = $catalogPath
}
else {
    if ($document.type -ne 'FeatureCollection') { throw 'Facility data must be a GeoJSON FeatureCollection.' }
    $seen = @{}
    foreach ($feature in $document.features) {
        if ($feature.geometry.type -ne 'Point' -or $feature.geometry.coordinates.Count -ne 2) { throw 'Every facility must be a Point.' }
        $properties = $feature.properties
        foreach ($name in @('id','cityId','name','category','address','sourceName','sourceUrl','importedAtUtc')) {
            if (-not $properties.$name) { throw "Facility is missing $name." }
        }
        if ($cityIds -notcontains $properties.cityId) { throw "Unsupported facility city: $($properties.cityId)" }
        if ($properties.category -notin @('platform-hub','pickup-point','service-centre')) { throw "Unsupported facility category: $($properties.category)" }
        if ($properties.platformVerified -isnot [bool]) { throw 'platformVerified must be true or false.' }
        if ($properties.category -in @('platform-hub','pickup-point') -and -not $properties.platformVerified) {
            throw 'Platform hubs and pickup points must be verified before import.'
        }
        $sourceUri = $null
        if (-not [Uri]::TryCreate([string]$properties.sourceUrl, [UriKind]::Absolute, [ref]$sourceUri) -or
            $sourceUri.Scheme -ne 'https') { throw 'Facility sourceUrl must be an absolute HTTPS URL.' }
        $lon, $lat = $feature.geometry.coordinates
        if ($lon -isnot [ValueType] -or $lat -isnot [ValueType] -or $lon -is [bool] -or $lat -is [bool] -or
            [Math]::Abs([double]$lon) -gt 180 -or [Math]::Abs([double]$lat) -gt 90 -or
            [double]::IsNaN($lon) -or [double]::IsNaN($lat)) { throw 'Facility coordinates must be valid longitude and latitude.' }
        if ($seen.ContainsKey($properties.id)) { throw "Duplicate facility ID: $($properties.id)" }
        $seen[$properties.id] = $true
        [datetime]::Parse($properties.importedAtUtc) | Out-Null
    }
    $destination = Join-Path $root 'Locations\facilities.v1.geojson'
}

Write-Host "Validated $Type data from $source"
if ($DryRun) { Write-Host 'Dry run complete; no files changed.'; exit 0 }
Copy-Item -LiteralPath $source -Destination $destination -Force
Write-Host "Imported reviewed $Type data to $destination. Restart the API to load it."
