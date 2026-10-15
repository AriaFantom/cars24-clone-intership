"use client";

import { formatRupees } from "@/lib/demo-cars";
import type { RegionalPrice } from "@/lib/api";

export function RegionalPricePanel({ pricing }: { pricing?: RegionalPrice | null }) {
  if (!pricing) return <p className="text-xs text-muted-foreground">Regional recommendation unavailable.</p>;
  const fuelCurrent = pricing.fuel && !pricing.fuel.stale;
  return (
    <details className="rounded-lg border bg-muted/20 p-3 text-sm">
      <summary className="cursor-pointer font-medium">Recommended Price: {formatRupees(pricing.recommendedPrice)}</summary>
      <div className="mt-3 space-y-2 text-xs text-muted-foreground">
        <p>Base price: {formatRupees(pricing.basePrice)} · Region: {pricing.regionName} ({pricing.regionSource})</p>
        {pricing.automationEnabled && <p>Regional asking price: {formatRupees(pricing.effectivePrice)}
          {pricing.constrainedBySellerLimits ? " (seller limit applied)" : ""}</p>}
        {pricing.automationEnabled && pricing.sellerMinimumPrice && pricing.sellerMaximumPrice &&
          <p>Seller-approved range: {formatRupees(pricing.sellerMinimumPrice)}–{formatRupees(pricing.sellerMaximumPrice)}</p>}
        <p>Classification: {pricing.bodyType}{pricing.isOffRoad ? " · off-road" : ""}</p>
        {pricing.adjustments.length ? <ul className="list-disc space-y-1 pl-5">
          {pricing.adjustments.map((item) => <li key={item.code}>{item.label}: +{item.percent}%</li>)}
        </ul> : <p>No regional or seasonal adjustment applies.</p>}
        {fuelCurrent && <p>Observed fuel prices: petrol ₹{pricing.fuel!.petrolPrice ?? "—"}/L, diesel ₹{pricing.fuel!.dieselPrice ?? "—"}/L. Updated {pricing.fuel!.sourceUpdatedAtUtc ? new Date(pricing.fuel!.sourceUpdatedAtUtc).toLocaleString() : "time unavailable"}. Fuel data is informational and does not change this price. <a className="underline" href={pricing.fuel!.sourceUrl} target="_blank" rel="noreferrer">{pricing.fuel!.sourceName}</a></p>}
        {pricing.fuel?.stale && <p>Fuel data is older than 48 hours, so it is omitted from the current-market explanation.</p>}
        {!pricing.fuel && <p>Current fuel observations are unavailable. Rule-based pricing remains available.</p>}
        <p>{pricing.methodology}</p>
        <p>Rules {pricing.rulesVersion} · calculated {new Date(pricing.calculatedAtUtc).toLocaleString()}</p>
      </div>
    </details>
  );
}
