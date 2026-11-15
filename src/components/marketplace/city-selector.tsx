"use client";

import { useEffect, useId, useMemo, useRef, useState } from "react";
import { Check, LocateFixed, MapPin, X } from "lucide-react";
import { api, errorMessage, type City, type CityResolution } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { cn } from "@/lib/utils";

export function CitySelector({ cities, value, onSelect, compact = false }: {
  cities: City[];
  value: string;
  onSelect: (city: City) => void;
  compact?: boolean;
}) {
  const listId = useId();
  const root = useRef<HTMLDivElement>(null);
  const selected = cities.find((city) => city.id === value);
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const [locating, setLocating] = useState(false);
  const [message, setMessage] = useState("");
  const [candidate, setCandidate] = useState<City | null>(null);
  const matches = useMemo(() => {
    const term = query.trim().toLowerCase();
    return cities.filter((city) => !term || `${city.name} ${city.state} ${city.aliases.join(" ")}`.toLowerCase().includes(term)).slice(0, 12);
  }, [cities, query]);

  useEffect(() => {
    const close = (event: MouseEvent) => { if (!root.current?.contains(event.target as Node)) setOpen(false); };
    document.addEventListener("mousedown", close);
    return () => document.removeEventListener("mousedown", close);
  }, []);

  const useMyLocation = () => {
    setMessage(""); setCandidate(null);
    if (!navigator.geolocation) { setMessage("Location services are not supported here. Choose a city manually."); return; }
    setLocating(true);
    navigator.geolocation.getCurrentPosition(async (position) => {
      try {
        const result = await api<CityResolution>("/api/locations/resolve", { method: "POST", body: JSON.stringify({
          latitude: position.coords.latitude, longitude: position.coords.longitude, accuracyMeters: position.coords.accuracy,
        }) });
        setMessage(result.message);
        setCandidate(result.city);
      } catch (reason) { setMessage(errorMessage(reason)); }
      finally { setLocating(false); }
    }, (failure) => {
      setLocating(false);
      setMessage(failure.code === failure.PERMISSION_DENIED ? "Location permission was denied. Choose a city manually." : "We could not determine your city. Choose it manually.");
    }, { enableHighAccuracy: false, timeout: 10_000, maximumAge: 300_000 });
  };

  return <div ref={root} className={cn("relative", compact ? "w-40 sm:w-56" : "w-full")}>
    <Button type="button" variant="outline" className="h-11 w-full justify-start gap-2 bg-background text-foreground"
      aria-haspopup="listbox" aria-expanded={open} onClick={() => setOpen((current) => !current)}>
      <MapPin className="size-4 shrink-0" aria-hidden="true" /><span className="truncate">{selected ? `${selected.name}, ${selected.state}` : "Choose your city"}</span>
    </Button>
    {open && <div className="absolute left-0 top-full z-[70] mt-2 w-full min-w-72 rounded-xl border bg-popover p-3 text-popover-foreground shadow-xl">
      <div className="relative"><Input autoFocus value={query} onChange={(event) => setQuery(event.target.value.slice(0, 80))}
        placeholder="Search city" role="combobox" aria-controls={listId} aria-expanded="true" className="pr-9" />
        {query && <button type="button" className="absolute right-2 top-1/2 -translate-y-1/2 rounded p-1" aria-label="Clear city search" onClick={() => setQuery("")}><X className="size-4" /></button>}
      </div>
      <Button type="button" variant="ghost" className="mt-2 w-full justify-start" disabled={locating} onClick={useMyLocation}>
        <LocateFixed className="size-4" aria-hidden="true" />{locating ? "Finding your city…" : "Use my location"}
      </Button>
      {message && <div className="mt-2 rounded-lg bg-muted p-2 text-xs" role="status"><p>{message}</p>{candidate && <Button size="sm" className="mt-2" onClick={() => { onSelect(candidate); setOpen(false); setCandidate(null); }}><Check className="size-4" />Confirm {candidate.name}</Button>}</div>}
      <div id={listId} role="listbox" aria-label="Supported cities" className="mt-2 max-h-64 overflow-y-auto border-t pt-2">
        {matches.map((city) => <button key={city.id} type="button" role="option" aria-selected={city.id === value}
          className="flex min-h-11 w-full items-center justify-between rounded-lg px-3 py-2 text-left text-sm hover:bg-accent focus-visible:bg-accent"
          onClick={() => { onSelect(city); setOpen(false); setQuery(""); setCandidate(null); setMessage(""); }}>
          <span><strong className="block">{city.name}</strong><span className="text-xs text-muted-foreground">{city.state}</span></span>
          {city.id === value && <Check className="size-4" aria-hidden="true" />}
        </button>)}
        {!matches.length && <p className="p-3 text-sm text-muted-foreground">No supported city matches that search.</p>}
      </div>
    </div>}
  </div>;
}
