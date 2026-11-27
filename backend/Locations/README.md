# Location catalog maintenance

`cities.v1.json` is the server-owned list of discovery cities. City IDs are stable and each pricing region must exist in `Pricing/rules.v1.json`. The first release uses deliberately conservative service-area polygons. Replace them only with reviewed administrative GeoJSON and record its source and licence in the catalog.

`facilities.v1.geojson` accepts reviewed Point features. Required properties are `id`, `cityId`, `name`, `category` (`platform-hub`, `pickup-point`, or `service-centre`), `address`, `platformVerified`, `sourceName`, `sourceUrl`, and ISO-8601 `importedAtUtc`. Platform records must not be added until the address has been verified. Third-party records should retain the OpenStreetMap element ID and attribution and be refreshed at least every 30 days.

Validate a reviewed export without changing the catalog:

```powershell
.\scripts\import-location-data.ps1 -Type facilities -SourcePath .\reviewed-facilities.geojson -DryRun
```

Remove `-DryRun` only after review to replace the versioned catalog file. Restart the API afterward.

Use GeoJSON coordinate order **longitude, latitude** and an HTTPS source URL. Preserve the original OpenStreetMap element URL (for example, the linked node or way) when importing third-party records, and leave their `platformVerified` flag false. The date displayed to visitors comes from `importedAtUtc`. Distances are measured in a straight line from the selected catalog city centre.

Public OpenStreetMap tiles are best-effort and must not be prefetched or used offline. Public Nominatim is not used for autocomplete or bulk facility discovery. Production may set `NEXT_PUBLIC_OSM_TILE_URL` to a compliant provider or self-hosted tile service.
