"use client";

import dynamic from "next/dynamic";
import { useEffect, useMemo, useState } from "react";
import { Building2, ChevronDown, MapPinned, Wrench } from "lucide-react";
import { api, errorMessage, type City, type Facility } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Checkbox } from "@/components/ui/checkbox";
import { Skeleton } from "@/components/ui/skeleton";

const FacilityMap = dynamic(() => import("./facility-map"), { ssr: false, loading: () => <Skeleton className="h-80 rounded-xl" role="status" aria-label="Loading map" /> });
const labels = { "platform-hub": "Platform hubs", "pickup-point": "Pickup points", "service-centre": "Service centres" } as const;
const distanceFormat = new Intl.NumberFormat("en-IN", { maximumFractionDigits: 1 });

function FacilityDetails({ facility }: { facility: Facility }) {
  const distance = facility.distanceFromCityCenterKm;
  return (
    <article className="rounded-xl border p-4">
      <div className="flex items-start gap-3">
        {facility.category === "service-centre" ? <Wrench className="mt-0.5 size-4" aria-hidden="true" /> : <Building2 className="mt-0.5 size-4" aria-hidden="true" />}
        <div>
          <h3 className="font-semibold">{facility.name}</h3>
          <p className="text-sm text-muted-foreground">{facility.address}</p>
          {distance != null && <p className="mt-1 text-sm">{distanceFormat.format(distance)} km from city centre (straight line)</p>}
          <p className="mt-2 text-xs">{facility.platformVerified ? "Verified platform location" : "Independent third-party location"}</p>
          {facility.potentiallyOutdated && <p className="mt-1 text-xs text-amber-700">Details may be out of date.</p>}
          <p className="mt-2 text-xs text-muted-foreground">
            {facility.sourceName}
            {" · Reviewed "}{new Date(facility.importedAtUtc).toLocaleDateString("en-IN", { timeZone: "UTC" })}
          </p>
        </div>
      </div>
    </article>
  );
}

export function FacilitiesPanel({ city }: { city: City }) {
  const [open, setOpen] = useState(false);
  const [facilities, setFacilities] = useState<Facility[]>([]);
  const [categories, setCategories] = useState<string[]>(Object.keys(labels));
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");
  useEffect(() => {
    if (!open) return;
    const controller = new AbortController();
    api<{ facilities: Facility[] }>(`/api/locations/facilities?cityId=${encodeURIComponent(city.id)}`, { signal: controller.signal })
      .then((data) => { if (!controller.signal.aborted) { setFacilities(data.facilities); setError(""); } })
      .catch((reason) => { if (!controller.signal.aborted) setError(errorMessage(reason)); })
      .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [city.id, open]);
  const visible = useMemo(() => facilities.filter((item) => categories.includes(item.category)), [facilities, categories]);
  const toggle = (category: string) => setCategories((current) => current.includes(category) ? current.filter((item) => item !== category) : [...current, category]);
  return <Card><CardContent className="min-w-0">
    <Button variant="ghost" className="min-w-0 w-full justify-between text-left" onClick={() => { const next = !open; if (next) setLoading(true); setOpen(next); }} aria-expanded={open} aria-controls="nearby-facilities">
      <span className="flex min-w-0 items-start gap-3"><MapPinned className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden="true" /><strong className="min-w-0 truncate">Services and pickup points in {city.name}</strong></span>
      <ChevronDown className={`size-4 shrink-0 transition-transform ${open ? "rotate-180" : ""}`} aria-hidden="true" />
    </Button>
    {open && <div id="nearby-facilities" className="mt-5 space-y-4">
      <fieldset><legend className="sr-only">Facility categories</legend><div className="flex flex-wrap gap-2">{Object.entries(labels).map(([key, label]) => <label key={key} className="flex cursor-pointer items-center gap-2 rounded-full border px-3 py-2 text-sm"><Checkbox checked={categories.includes(key)} onCheckedChange={() => toggle(key)} />{label}</label>)}</div></fieldset>
      {loading ? <Skeleton className="h-80 rounded-xl" role="status" aria-label="Loading nearby facilities" /> : error ? <p role="alert" className="rounded-lg border p-3 text-sm">{error}</p> : <>
        <FacilityMap city={city} facilities={visible} />
        <div className="grid gap-3 sm:grid-cols-2" aria-label="Accessible facility list">
          {visible.map((facility) => <FacilityDetails key={facility.id} facility={facility} />)}
          {!visible.length && <div className="rounded-xl border border-dashed p-5 text-sm text-muted-foreground sm:col-span-2">No locations in the selected categories.</div>}
        </div>
      </>}
    </div>}
  </CardContent></Card>;
}
