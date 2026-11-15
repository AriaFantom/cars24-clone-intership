"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { CarFront, ChevronDown, ChevronLeft, ChevronRight, Heart, MapPin, ShieldCheck, SlidersHorizontal, Sparkles, X } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { ImagePlaceholder } from "@/components/landing/image-placeholder";
import { formatRupees } from "@/lib/demo-cars";
import { api, errorMessage, type Car, type CarSearchFacets, type CarSearchItem, type CarSearchResponse, type City, type CityCatalog, type User } from "@/lib/api";
import { BookingForm } from "./booking-form";
import { ListingActions } from "./listing-actions";
import { MaintenancePanel } from "./maintenance-panel";
import { MarketplaceNav } from "./marketplace-nav";
import { PredictiveCarSearch } from "./predictive-car-search";
import { RegionalPricePanel } from "./regional-price-panel";
import { CitySelector } from "./city-selector";
import { FacilitiesPanel } from "./facilities-panel";
import { carFallbackImage } from "@/lib/car-images";

const emptyFacets: CarSearchFacets = { brands: [], models: [], fuels: [], transmissions: [], bodyTypes: [], owners: [], locations: [], categories: [] };
const multiKeys = ["brand", "model", "fuel", "transmission", "bodyType", "owner", "category"] as const;
type MultiKey = (typeof multiKeys)[number];
type SearchState = {
  q: string; brand: string[]; model: string[]; fuel: string[]; transmission: string[];
  bodyType: string[]; owner: string[]; category: string[];
  minPrice: string; maxPrice: string; minYear: string; maxYear: string; minKm: string; maxKm: string;
  sort: string; page: number;
};
const initialSearch: SearchState = {
  q: "", brand: [], model: [], fuel: [], transmission: [], bodyType: [], owner: [], category: [],
  minPrice: "", maxPrice: "", minYear: "", maxYear: "", minKm: "", maxKm: "", sort: "relevance", page: 1,
};
const promotions = [
  { title: "Every detail checked", detail: "Explore cars with clear information.", icon: ShieldCheck },
  { title: "Find your perfect fit", detail: "Compare models for every budget.", icon: CarFront },
  { title: "Your next drive awaits", detail: "Save favourites and watch their prices.", icon: Sparkles },
];

function readSearch(): SearchState {
  const params = new URLSearchParams(window.location.search);
  const state = { ...initialSearch } as SearchState;
  state.q = (params.get("q") ?? "").slice(0, 120);
  for (const key of multiKeys) state[key] = params.getAll(key).filter(Boolean);
  for (const key of ["minPrice", "maxPrice", "minYear", "maxYear", "minKm", "maxKm"] as const) state[key] = params.get(key) ?? "";
  state.sort = ["relevance", "newest", "price-asc", "price-desc"].includes(params.get("sort") ?? "") ? params.get("sort")! : "relevance";
  state.page = Math.max(1, Number(params.get("page")) || 1);
  return state;
}

function toParams(state: SearchState, cityId: string) {
  const params = new URLSearchParams();
  if (state.q) params.set("q", state.q);
  for (const key of multiKeys) for (const value of state[key]) params.append(key, value);
  for (const key of ["minPrice", "maxPrice", "minYear", "maxYear", "minKm", "maxKm"] as const) if (state[key]) params.set(key, state[key]);
  if (state.sort !== "relevance") params.set("sort", state.sort);
  if (state.page > 1) params.set("page", String(state.page));
  params.set("pageSize", "24");
  if (cityId) params.set("cityId", cityId);
  return params;
}

function CarCard({ item, saved, onSave, onBook, regionId, regionConfirmed }: {
  item: CarSearchItem; saved: boolean; onSave: () => Promise<void>; onBook: () => void; regionId: string; regionConfirmed: boolean;
}) {
  const { car } = item;
  const [saveStatus, setSaveStatus] = useState("");
  return <Card id={`car-${car.id}`} className="overflow-hidden rounded-2xl py-0 shadow-sm">
    <div className="relative aspect-video bg-muted/40 p-3">
      <ImagePlaceholder label={`${car.brand} ${car.model} photo`} src={carFallbackImage(car)}
        alt={`Representative image for ${car.brand} ${car.model}`} fit="contain" className="h-full" />
      <Button variant="outline" size="icon-sm" className="absolute right-5 top-5 rounded-full"
        aria-label={saved ? `Remove ${car.model} from saved cars` : `Save ${car.model}`} aria-pressed={saved}
        onClick={() => void onSave().catch((error) => setSaveStatus(errorMessage(error)))}>
        <Heart className={saved ? "fill-primary text-primary" : ""} aria-hidden="true" />
      </Button>
    </div>
    <CardContent className="flex flex-1 flex-col gap-3 p-4">
      <div><Badge className="mb-2">{car.category}</Badge><h3 className="font-semibold leading-tight">{car.specs.year} {car.brand} {car.model}</h3><p className="mt-1 text-xs text-muted-foreground">{car.variant}</p></div>
      {item.mismatches.length > 0 && <div className="space-y-1" aria-label="Differences from your filters">
        {item.mismatches.map((message) => <p key={message} className="rounded-md bg-amber-50 px-2 py-1 text-xs text-amber-900">{message}</p>)}
      </div>}
      <div className="flex flex-wrap gap-1.5 text-xs text-muted-foreground">
        {[`${car.specs.km.toLocaleString()} km`, car.specs.fuel, car.specs.transmission].map((fact) => <span key={fact} className="rounded-md bg-muted px-2 py-1">{fact}</span>)}
      </div>
      <div className="mt-auto border-t pt-3"><strong className="text-xl">{formatRupees(car.pricing?.effectivePrice ?? car.price)}</strong>
        {car.pricing?.automationEnabled && car.pricing.effectivePrice !== car.price && <p className="text-xs text-muted-foreground">Base price {formatRupees(car.price)}</p>}
        <p className="mt-2 flex items-center gap-1 text-xs text-muted-foreground"><MapPin className="size-3.5" aria-hidden="true" />{car.location}</p>
      </div>
      <MaintenancePanel car={car} /><RegionalPricePanel pricing={car.pricing} />
      <ListingActions car={car} regionId={regionId || car.pricing?.regionId || ""} regionConfirmed={regionConfirmed || car.pricing?.regionSource === "listing"} />
      {saveStatus && <p role="status" className="text-xs">{saveStatus}</p>}<Button onClick={onBook}>Book / test drive</Button>
    </CardContent>
  </Card>;
}

function FilterGroup({ title, values, selected, onToggle }: { title: string; values: string[]; selected: string[]; onToggle: (value: string) => void }) {
  if (!values.length) return null;
  return <fieldset className="space-y-2 border-t pt-5"><legend className="text-sm font-semibold">{title}</legend>
    <div className="max-h-44 space-y-1 overflow-y-auto pr-1">{values.map((value) => <label key={value} className="flex min-h-10 cursor-pointer items-center gap-2 rounded-md px-2 text-sm hover:bg-muted">
      <input type="checkbox" className="size-4 accent-primary" checked={selected.includes(value)} onChange={() => onToggle(value)} /><span>{value}</span>
    </label>)}</div>
  </fieldset>;
}

export function SearchableBuyCarExperience() {
  const [search, setSearch] = useState<SearchState>(initialSearch);
  const [stateReady, setStateReady] = useState(false);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [savedIds, setSavedIds] = useState<string[]>([]);
  const [signedIn, setSignedIn] = useState(false);
  const [cities, setCities] = useState<City[]>([]);
  const [cityId, setCityId] = useState("");
  const [cityReady, setCityReady] = useState(false);
  const [response, setResponse] = useState<CarSearchResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [refresh, setRefresh] = useState(0);
  const [selectedCar, setSelectedCar] = useState<Car | null>(null);
  const requestSequence = useRef(0);

  useEffect(() => {
    let active = true;
    queueMicrotask(() => { if (active) { setSearch(readSearch()); setStateReady(true); } });
    const restore = () => setSearch(readSearch());
    window.addEventListener("popstate", restore); return () => { active = false; window.removeEventListener("popstate", restore); };
  }, []);

  useEffect(() => {
    let active = true;
    const stored = localStorage.getItem("cars24.cityId") ?? "";
    const requested = new URLSearchParams(window.location.search).get("cityId") ?? "";
    api<CityCatalog>("/api/locations/cities").then((catalog) => {
      if (!active) return;
      setCities(catalog.cities);
      const chosen = catalog.cities.find((city) => city.id === requested)?.id ?? catalog.cities.find((city) => city.id === stored)?.id ?? "";
      if (stored && !catalog.cities.some((city) => city.id === stored)) localStorage.removeItem("cars24.cityId");
      setCityId(chosen);
    }).catch((reason) => { if (active) setError(errorMessage(reason)); }).finally(() => { if (active) setCityReady(true); });
    return () => { active = false; };
  }, []);

  useEffect(() => { api<User>("/api/users/me").then(() => { setSignedIn(true); return api<string[]>("/api/marketplace/saved-cars"); }).then(setSavedIds).catch(() => setSignedIn(false)); }, []);

  useEffect(() => {
    if (!stateReady || !cityReady) return;
    if (!cityId) return;
    const params = toParams(search, cityId);
    const visibleParams = new URLSearchParams(params); visibleParams.delete("pageSize");
    window.history.replaceState(null, "", `/buy-car${visibleParams.size ? `?${visibleParams}` : ""}`);
    const controller = new AbortController(); const sequence = ++requestSequence.current;
    const timer = window.setTimeout(() => {
      setLoading(true);
      api<CarSearchResponse>(`/api/cars/search?${params}`, { signal: controller.signal }).then((data) => {
        if (sequence !== requestSequence.current) return; setResponse(data); setError("");
      }).catch((reason) => { if (sequence === requestSequence.current && !controller.signal.aborted) setError(errorMessage(reason)); })
        .finally(() => { if (sequence === requestSequence.current) setLoading(false); });
    }, 150);
    return () => { window.clearTimeout(timer); controller.abort(); };
  }, [search, cityId, cityReady, stateReady, refresh]);

  const update = useCallback((patch: Partial<SearchState>) => setSearch((current) => ({ ...current, ...patch, page: patch.page ?? 1 })), []);
  const toggle = useCallback((key: MultiKey, value: string) => setSearch((current) => ({ ...current, [key]: current[key].includes(value) ? current[key].filter((item) => item !== value) : [...current[key], value], page: 1 })), []);
  const resetFilters = useCallback(() => setSearch(initialSearch), []);
  const selectedCity = cities.find((city) => city.id === cityId) ?? null;
  const chooseCity = useCallback((city: City) => {
    localStorage.setItem("cars24.cityId", city.id);
    localStorage.setItem("cars24.pricingRegion", city.pricingRegionId);
    setCityId(city.id); setSearch(initialSearch); setResponse(null); setSelectedCar(null);
  }, []);
  const facets = response?.filters ?? emptyFacets;
  const chips = useMemo(() => {
    const result: { key: string; label: string; remove: () => void }[] = [];
    if (search.q) result.push({ key: "q", label: `Search: ${search.q}`, remove: () => update({ q: "" }) });
    for (const key of multiKeys) for (const value of search[key]) result.push({ key: `${key}-${value}`, label: value, remove: () => toggle(key, value) });
    for (const [key, label] of [["minPrice", "Min price"], ["maxPrice", "Max price"], ["minYear", "From year"], ["maxYear", "To year"], ["minKm", "Min km"], ["maxKm", "Max km"]] as const)
      if (search[key]) result.push({ key, label: `${label}: ${Number(search[key]).toLocaleString("en-IN")}`, remove: () => update({ [key]: "" }) });
    return result;
  }, [search, toggle, update]);

  const save = async (car: Car) => {
    if (!signedIn) throw new Error("Please sign in to save cars and receive price alerts.");
    const alreadySaved = savedIds.includes(car.id);
    await api(`/api/marketplace/saved-cars/${car.id}${alreadySaved ? "/remove" : ""}`, { method: "POST", body: alreadySaved ? undefined : JSON.stringify({ regionId: selectedCity?.pricingRegionId || car.pricing?.regionId }) });
    setSavedIds((ids) => alreadySaved ? ids.filter((id) => id !== car.id) : [...ids, car.id]); setRefresh((value) => value + 1);
  };
  const renderCards = (items: CarSearchItem[]) => <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">{items.map((item) => <CarCard key={item.car.id} item={item} saved={savedIds.includes(item.car.id)} regionId={selectedCity?.pricingRegionId ?? ""} regionConfirmed
    onSave={() => save(item.car)} onBook={() => { setSelectedCar(item.car); window.scrollTo({ top: 0, behavior: "smooth" }); }} />)}</div>;

  if (cityReady && !selectedCity) return <><MarketplaceNav active="/buy-car" /><main className="mx-auto flex min-h-[65vh] max-w-2xl items-center px-4 py-12"><Card className="w-full rounded-3xl shadow-sm"><CardContent className="space-y-5 p-7 sm:p-10"><div className="flex size-12 items-center justify-center rounded-2xl bg-primary/10 text-primary"><MapPin aria-hidden="true" /></div><div><h1 className="text-3xl font-bold tracking-tight">Choose where you want to shop</h1><p className="mt-2 text-muted-foreground">We show cars only in your selected city and use the same city for regional price recommendations.</p></div><CitySelector cities={cities} value={cityId} onSelect={chooseCity} />{error && <p role="alert" className="text-sm text-destructive">{error}</p>}<p className="text-xs text-muted-foreground">Your precise location is used once to suggest a city and is not stored.</p></CardContent></Card></main></>;

  return <><MarketplaceNav active="/buy-car" />
    <main className="mx-auto grid max-w-7xl gap-6 overflow-x-clip px-4 py-8 sm:px-6 lg:grid-cols-[280px_minmax(0,1fr)] lg:px-8">
      <div className="lg:hidden"><Button variant="outline" onClick={() => setFiltersOpen(!filtersOpen)} aria-expanded={filtersOpen} aria-controls="car-filters"><SlidersHorizontal className="size-4" aria-hidden="true" /> Filters <ChevronDown className="size-4" aria-hidden="true" /></Button></div>
      <aside id="car-filters" aria-label="Car filters" className={filtersOpen ? "block" : "hidden lg:block"}>
        <Card className="rounded-2xl py-0 shadow-sm"><CardContent className="space-y-5 p-5">
          <div className="flex items-center justify-between"><h2 className="font-semibold">Filter cars</h2><Button variant="ghost" size="xs" onClick={resetFilters}>Clear all</Button></div>
          <RangeFields labelOne="Min price" labelTwo="Max price" valueOne={search.minPrice} valueTwo={search.maxPrice} onOne={(value) => update({ minPrice: value })} onTwo={(value) => update({ maxPrice: value })} />
          <RangeFields labelOne="Year from" labelTwo="Year to" valueOne={search.minYear} valueTwo={search.maxYear} onOne={(value) => update({ minYear: value })} onTwo={(value) => update({ maxYear: value })} min={1886} max={2100} />
          <RangeFields labelOne="Km from" labelTwo="Km to" valueOne={search.minKm} valueTwo={search.maxKm} onOne={(value) => update({ minKm: value })} onTwo={(value) => update({ maxKm: value })} />
          <FilterGroup title="Brand" values={facets.brands} selected={search.brand} onToggle={(value) => toggle("brand", value)} />
          <FilterGroup title="Model" values={facets.models} selected={search.model} onToggle={(value) => toggle("model", value)} />
          <FilterGroup title="Fuel" values={facets.fuels} selected={search.fuel} onToggle={(value) => toggle("fuel", value)} />
          <FilterGroup title="Transmission" values={facets.transmissions} selected={search.transmission} onToggle={(value) => toggle("transmission", value)} />
          <FilterGroup title="Body type" values={facets.bodyTypes} selected={search.bodyType} onToggle={(value) => toggle("bodyType", value)} />
          <FilterGroup title="Ownership" values={facets.owners} selected={search.owner} onToggle={(value) => toggle("owner", value)} />
          <FilterGroup title="Category" values={facets.categories} selected={search.category} onToggle={(value) => toggle("category", value)} />
        </CardContent></Card>
      </aside>
      <div className="min-w-0 space-y-7">
        <section className="rounded-2xl border bg-card p-4" aria-labelledby="city-heading"><div className="flex flex-col items-stretch gap-3 sm:flex-row sm:items-center"><div className="min-w-0 flex-1"><h2 id="city-heading" className="text-sm font-semibold">Shopping in {selectedCity?.name}</h2><p className="text-xs text-muted-foreground">Listings, suggestions, filters, and regional prices all use this city.</p></div><div className="w-full sm:w-56 sm:shrink-0"><CitySelector cities={cities} value={cityId} onSelect={chooseCity} /></div></div></section>
        <PredictiveCarSearch cityId={cityId} value={search.q} onValueChange={(q) => update({ q })} onSubmit={(q) => update({ q })} />
        {chips.length > 0 && <div className="flex flex-wrap items-center gap-2" aria-label="Active filters">{chips.map((chip) => <Button key={chip.key} variant="secondary" size="sm" onClick={chip.remove}>{chip.label}<X className="size-3.5" aria-hidden="true" /></Button>)}<Button variant="ghost" size="sm" onClick={resetFilters}>Clear all</Button></div>}
        <div className="flex snap-x gap-3 overflow-x-auto pb-2 sm:grid sm:grid-cols-3 sm:overflow-visible sm:pb-0">{promotions.map(({ title, detail, icon: Icon }) => <Card key={title} className="min-w-[80%] snap-start rounded-2xl bg-primary py-0 text-primary-foreground shadow-none sm:min-w-0"><CardContent className="flex min-h-28 flex-col justify-between p-4"><Icon className="size-6" aria-hidden="true" /><div><h2 className="text-sm font-semibold">{title}</h2><p className="mt-1 text-xs text-primary-foreground/75">{detail}</p></div></CardContent></Card>)}</div>
        {selectedCity && <FacilitiesPanel city={selectedCity} />}
        {selectedCar && <BookingForm key={selectedCar.id} car={selectedCar} regionId={selectedCity?.pricingRegionId || selectedCar.pricing?.regionId || ""} regionConfirmed onClose={() => setSelectedCar(null)} />}
        {error && <div role="alert" className="rounded-lg border p-4"><p>{error}</p><Button className="mt-2" variant="outline" onClick={() => setRefresh((value) => value + 1)}>Try again</Button></div>}
        <section aria-labelledby="used-cars-heading" className="space-y-5">
          <div className="flex flex-col items-stretch gap-3 sm:flex-row sm:items-end sm:justify-between"><div><p className="mb-1 text-sm text-muted-foreground">Explore with confidence</p><h1 id="used-cars-heading" className="text-2xl font-bold tracking-tight sm:text-3xl">Used cars in {selectedCity?.name}</h1><p className="mt-1 text-sm text-muted-foreground" aria-live="polite">{loading && !response ? "Finding cars…" : `${response?.exactMatchTotal ?? 0} ${(response?.exactMatchTotal ?? 0) === 1 ? "car" : "cars"} found`}</p></div>
            <label className="flex w-full min-w-0 items-center justify-between text-sm font-medium sm:block sm:w-auto">Sort by<select className="ml-2 h-10 w-32 max-w-[55vw] rounded-md border bg-background px-3" value={search.sort} onChange={(event) => update({ sort: event.target.value })}><option value="relevance">Relevance</option><option value="newest">Newest</option><option value="price-asc">Price low–high</option><option value="price-desc">Price high–low</option></select></label>
          </div>
          {loading && <div role="status" className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3" aria-label="Loading search results">{[0, 1, 2].map((item) => <div key={item} className="h-96 animate-pulse rounded-2xl border bg-muted/50" />)}</div>}
          {!loading && !error && response && (response.results.length ? renderCards(response.results) : <Card className="rounded-2xl text-center"><CardContent><CarFront className="mx-auto mb-3 size-10 text-muted-foreground" aria-hidden="true" /><h2 className="font-semibold">No exact matches yet</h2><p className="mt-1 text-sm text-muted-foreground">Try removing one filter, widening your year or kilometre range, or checking the spelling.</p><Button className="mt-4" onClick={resetFilters}>Clear filters</Button></CardContent></Card>)}
          {!loading && response && response.totalPages > 1 && <nav aria-label="Search result pages" className="flex items-center justify-center gap-3"><Button variant="outline" size="sm" disabled={search.page <= 1} onClick={() => update({ page: search.page - 1 })}><ChevronLeft aria-hidden="true" /> Previous</Button><span className="text-sm">Page {response.page} of {response.totalPages}</span><Button variant="outline" size="sm" disabled={search.page >= response.totalPages} onClick={() => update({ page: search.page + 1 })}>Next <ChevronRight aria-hidden="true" /></Button></nav>}
        </section>
        {!loading && !error && response && response.similarCars.length > 0 && <section aria-labelledby="similar-cars-heading" className="space-y-4 border-t pt-7"><div><h2 id="similar-cars-heading" className="text-xl font-bold">Similar cars</h2><p className="mt-1 text-sm text-muted-foreground">These keep your budget and other filters, while relaxing only year by up to 2 years or distance by up to 20,000 km.</p></div>{renderCards(response.similarCars)}</section>}
      </div>
    </main>
  </>;
}

function RangeFields({ labelOne, labelTwo, valueOne, valueTwo, onOne, onTwo, min = 0, max }: {
  labelOne: string; labelTwo: string; valueOne: string; valueTwo: string; onOne: (value: string) => void; onTwo: (value: string) => void; min?: number; max?: number;
}) {
  return <div className="grid grid-cols-2 gap-2 border-t pt-5"><label className="text-sm font-semibold">{labelOne}<Input type="number" min={min} max={max} value={valueOne} onChange={(event) => onOne(event.target.value)} className="mt-1" /></label><label className="text-sm font-semibold">{labelTwo}<Input type="number" min={min} max={max} value={valueTwo} onChange={(event) => onTwo(event.target.value)} className="mt-1" /></label></div>;
}

