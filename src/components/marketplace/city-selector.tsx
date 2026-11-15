"use client";

import { useId, useMemo, useState } from "react";
import { Check, LocateFixed, MapPin, X } from "lucide-react";
import { api, errorMessage, type City, type CityResolution } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { cn } from "@/lib/utils";

export function CitySelector({ cities, value, onSelect, compact = false }: {
  cities: City[];
  value: string;
  onSelect: (city: City) => void;
  compact?: boolean;
}) {
  const listId = useId();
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

  return <div className={cn("min-w-0", compact ? "w-40 sm:w-56" : "w-full")}>
    <Popover open={open} onOpenChange={setOpen}>
    <PopoverTrigger asChild>
    <Button type="button" variant="outline" className="w-full justify-start">
      <MapPin data-icon="inline-start" aria-hidden="true" /><span className="truncate">{selected ? `${selected.name}, ${selected.state}` : "Choose your city"}</span>
    </Button>
    </PopoverTrigger>
    <PopoverContent align="start" collisionPadding={12} aria-label="Choose your city">
      <div className="relative"><Input autoFocus value={query} onChange={(event) => setQuery(event.target.value.slice(0, 80))}
        placeholder="Search city" aria-label="Search supported cities" aria-controls={listId} className="pr-9" />
        {query && <Button type="button" variant="ghost" size="icon-xs" className="absolute right-2 top-1/2 -translate-y-1/2" aria-label="Clear city search" onClick={() => setQuery("")}><X className="size-4" /></Button>}
      </div>
      <Button type="button" variant="ghost" className="mt-2 w-full justify-start" disabled={locating} onClick={useMyLocation}>
        <LocateFixed className="size-4" aria-hidden="true" />{locating ? "Finding your city…" : "Use my location"}
      </Button>
      {message && <div className="mt-2 rounded-lg bg-muted p-2 text-xs" role="status"><p>{message}</p>{candidate && <Button size="sm" className="mt-2" onClick={() => { onSelect(candidate); setOpen(false); setCandidate(null); }}><Check className="size-4" />Confirm {candidate.name}</Button>}</div>}
      <div id={listId} role="group" aria-label="Supported cities" className="mt-2 max-h-[min(16rem,40dvh)] overflow-y-auto border-t pt-2">
        {matches.map((city) => <Button key={city.id} type="button" variant="ghost" aria-current={city.id === value || undefined}
          className="w-full justify-between"
          onClick={() => { onSelect(city); setOpen(false); setQuery(""); setCandidate(null); setMessage(""); }}>
          <span className="truncate">{city.name}, {city.state}</span>
          {city.id === value && <Check className="size-4" aria-hidden="true" />}
        </Button>)}
        {!matches.length && <p className="p-3 text-sm text-muted-foreground">No supported city matches that search.</p>}
      </div>
    </PopoverContent>
    </Popover>
  </div>;
}
