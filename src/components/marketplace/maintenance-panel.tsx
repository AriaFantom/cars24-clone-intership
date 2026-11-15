"use client";

import { useState } from "react";
import { api, errorMessage, type Car, type MaintenanceEstimate } from "@/lib/api";
import { formatRupees } from "@/lib/demo-cars";
import { Button } from "@/components/ui/button";

export function MaintenancePanel({ car }: { car: Car }) {
  const [estimate, setEstimate] = useState<MaintenanceEstimate | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");
  const summary = car.maintenance;
  const level = summary?.level || "Estimate unavailable";
  const available = summary?.status === "available" && summary.monthlyEstimate !== null;

  async function load() {
    if (estimate || loading) return;
    setLoading(true);
    setError("");
    try {
      setEstimate(await api<MaintenanceEstimate>(
        `/api/cars/${encodeURIComponent(car.id)}/maintenance-estimate`,
      ));
    } catch (cause) {
      setError(errorMessage(cause));
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="rounded-xl border bg-muted/30 p-3 text-sm">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className={`rounded-full px-2.5 py-1 text-xs font-semibold ${
          level === "Estimate unavailable"
            ? "bg-muted text-muted-foreground"
            : level.startsWith("High")
            ? "bg-amber-100 text-amber-900"
            : level.startsWith("Moderate")
              ? "bg-sky-100 text-sky-900"
              : "bg-emerald-100 text-emerald-900"
        }`}>{level}</span>
        <strong className="text-base">
          {available ? `${formatRupees(summary?.monthlyEstimate ?? 0)}/month` : "Estimate unavailable"}
        </strong>
      </div>
      <details className="mt-2 group" onToggle={(event) => {
        if (event.currentTarget.open) void load();
      }}>
        <summary className="cursor-pointer rounded text-sm font-medium text-primary underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary">
          Maintenance breakdown
        </summary>
        <div className="mt-3 space-y-3 border-t pt-3 text-xs leading-relaxed">
          {loading && <p role="status">Loading maintenance details…</p>}
          {error && (
            <div role="alert">
              <p>{error}</p>
              <Button type="button" variant="link" className="mt-1 h-auto p-0 font-semibold" onClick={() => void load()}>
                Try again
              </Button>
            </div>
          )}
          {estimate && (
            <>
              {estimate.summary.status === "available" && (
                <dl className="grid grid-cols-2 gap-x-3 gap-y-1">
                  <dt>Monthly planning range</dt>
                  <dd className="text-right font-semibold">
                    {formatRupees(estimate.monthlyLow!)}–{formatRupees(estimate.monthlyHigh!)}
                  </dd>
                  <dt>Annual total</dt>
                  <dd className="text-right">{formatRupees(estimate.annualTotal!)}</dd>
                  <dt>Annual servicing</dt>
                  <dd className="text-right">{formatRupees(estimate.annualService!)}</dd>
                  <dt>Annual wear and repair reserve</dt>
                  <dd className="text-right">{formatRupees(estimate.annualWearAndRepairReserve!)}</dd>
                </dl>
              )}
              <p className="font-medium">{estimate.summary.basis || "No researched cost data"} · Age ×{estimate.ageMultiplier.toFixed(2)} · Kilometres ×{estimate.mileageMultiplier.toFixed(2)}</p>
              <ul className="list-disc space-y-1 pl-4">
                {estimate.reasons.map((reason) => <li key={reason}>{reason}</li>)}
              </ul>
              <div>
                <p className="font-semibold">What to check next</p>
                <ul className="mt-1 list-disc space-y-1 pl-4">
                  {estimate.insights.map(({ text }) => <li key={text}>{text}</li>)}
                </ul>
              </div>
              <p className="text-muted-foreground">{estimate.methodology}</p>
              {estimate.sources.length > 0 && (
                <div>
                  <p className="font-semibold">Sources · researched {estimate.researchedAt}</p>
                  <ul className="mt-1 list-disc space-y-1 pl-4">
                    {estimate.sources.map((source) => (
                      <li key={source.url}>
                        <a href={source.url} target="_blank" rel="noopener noreferrer" className="underline underline-offset-2">
                          {source.title}
                        </a>
                      </li>
                    ))}
                  </ul>
                </div>
              )}
            </>
          )}
        </div>
      </details>
    </div>
  );
}
