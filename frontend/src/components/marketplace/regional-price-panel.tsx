"use client";

import { Fragment, useState } from "react";
import { Button } from "@/components/ui/button";
import { api, type RegionalPrice } from "@/lib/api";
import { formatRupees } from "@/lib/currency";

const litrePrice = new Intl.NumberFormat("en-IN", {
  style: "currency", currency: "INR", minimumFractionDigits: 2, maximumFractionDigits: 2,
});
const observationTime = new Intl.DateTimeFormat("en-IN", {
  dateStyle: "medium", timeStyle: "short", timeZone: "Asia/Kolkata",
});

export function RegionalPricePanel({ pricing, carId }: { pricing?: RegionalPrice | null; carId?: string }) {
  const [observation, setObservation] = useState<RegionalPrice["fuel"]>();
  const [loadState, setLoadState] = useState<"idle" | "loading" | "failed">("idle");

  if (!pricing) return <p className="text-xs text-muted-foreground">Regional recommendation unavailable.</p>;
  const { regionId } = pricing;
  const fuel = pricing.fuel ?? observation;
  const canLoad = !!carId && !!regionId;

  async function loadFuel() {
    if (!carId || !regionId || loadState === "loading") return;
    setLoadState("loading");
    try {
      const detail = await api<RegionalPrice>(
        `/api/cars/${encodeURIComponent(carId)}/recommended-price?regionId=${encodeURIComponent(regionId)}`,
      );
      setObservation(detail.fuel);
      setLoadState("idle");
    } catch {
      setLoadState("failed");
    }
  }

  return (
    <details className="rounded-lg border bg-muted/20 p-3 text-sm" onToggle={(event) => {
      if (event.currentTarget.open && canLoad && !pricing.fuel && observation === undefined) void loadFuel();
    }}>
      <summary className="cursor-pointer font-medium">Recommended Price: {formatRupees(pricing.recommendedPrice)}</summary>
      <div className="mt-3 space-y-2 text-xs text-muted-foreground">
        <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1">
          <dt>Base price</dt><dd className="text-right">{formatRupees(pricing.basePrice)}</dd>
          <dt>Region</dt><dd className="text-right">{pricing.regionName}</dd>
          {pricing.automationEnabled && <>
            <dt>Regional asking price</dt><dd className="text-right">{formatRupees(pricing.effectivePrice)}</dd>
            {pricing.sellerMinimumPrice != null && pricing.sellerMaximumPrice != null && <>
              <dt>Seller price range</dt>
              <dd className="text-right">{formatRupees(pricing.sellerMinimumPrice)}–{formatRupees(pricing.sellerMaximumPrice)}</dd>
            </>}
          </>}
          {pricing.adjustments.map(({ code, label, percent }) => (
            <Fragment key={code}>
              <dt>{code === "monsoon" ? "Monsoon adjustment" : code === "hill-market" ? "Hill-market adjustment" : label}</dt>
              <dd className="text-right">{percent > 0 ? "+" : ""}{percent}%</dd>
            </Fragment>
          ))}
        </dl>
        {fuel && !fuel.stale && (
          <div className="space-y-2 rounded-md border bg-background p-3">
            <p className="font-medium text-foreground">
              Fuel prices in {fuel.locationName || pricing.regionName}
              {fuel.locationType === "state" ? " (state observation)" : ""}
            </p>
            <dl className="grid grid-cols-2 gap-2">
              {fuel.petrolPrice !== null && <div><dt>Petrol</dt><dd className="font-semibold text-foreground">{litrePrice.format(fuel.petrolPrice)}/L</dd></div>}
              {fuel.dieselPrice !== null && <div><dt>Diesel</dt><dd className="font-semibold text-foreground">{litrePrice.format(fuel.dieselPrice)}/L</dd></div>}
            </dl>
            <p>
              {fuel.sourceUpdatedAtUtc && <>Observed <time dateTime={fuel.sourceUpdatedAtUtc}>{observationTime.format(new Date(fuel.sourceUpdatedAtUtc))} IST</time> · </>}
              {fuel.sourceName}
            </p>
          </div>
        )}
        {fuel?.stale && <p>Fuel prices out of date.</p>}
        {loadState === "loading" && <p role="status">Checking local fuel prices…</p>}
        {loadState === "failed" && <p role="status">Fuel prices could not be loaded. <Button variant="link" onClick={() => void loadFuel()}>Retry</Button></p>}
        {!fuel && loadState === "idle" && (!canLoad || observation === null) && <p>Fuel prices unavailable.</p>}
      </div>
    </details>
  );
}
