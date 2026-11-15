"use client";

import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { CarFront, ChevronLeft, ChevronRight, Heart, MapPin, SlidersHorizontal, X } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Empty, EmptyContent, EmptyDescription, EmptyHeader, EmptyMedia, EmptyTitle } from "@/components/ui/empty";
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle, SheetTrigger } from "@/components/ui/sheet";
import { NativeSelect } from "@/components/ui/native-select";
import { Skeleton } from "@/components/ui/skeleton";
import { ImagePlaceholder } from "@/components/landing/image-placeholder";
import { formatRupees } from "@/lib/demo-cars";
import { api, errorMessage, type Car, type CarSearchItem, type CarSearchResponse, type City, type CityCatalog, type User } from "@/lib/api";
import { BookingForm } from "./booking-form";
import { ListingActions } from "./listing-actions";
import { MaintenancePanel } from "./maintenance-panel";
import { MarketplaceNav } from "./marketplace-nav";
import { PredictiveCarSearch } from "./predictive-car-search";
import { RegionalPricePanel } from "./regional-price-panel";
import { CitySelector } from "./city-selector";
import { FacilitiesPanel } from "./facilities-panel";
import { carFallbackImage } from "@/lib/car-images";
import { CarSearchFilters, emptyFilters, getFilters, multiKeys, type FilterValues } from "./car-search-filters";

type MultiKey = (typeof multiKeys)[number];
type SearchState = FilterValues & { q: string; sort: string; page: number };
const initialSearch: SearchState = {
  ...emptyFilters, q: "", sort: "relevance", page: 1,
};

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
        .finally(() => { if (sequence === requestSequence.current && !controller.signal.aborted) setLoading(false); });
    }, 150);
    return () => { window.clearTimeout(timer); controller.abort(); };
  }, [search, cityId, cityReady, stateReady, refresh]);

  const update = useCallback((patch: Partial<SearchState>) => setSearch((current) => ({ ...current, ...patch, page: patch.page ?? 1 })), []);
  const toggle = useCallback((key: MultiKey, value: string) => setSearch((current) => ({ ...current, [key]: current[key].includes(value) ? current[key].filter((item) => item !== value) : [...current[key], value], page: 1 })), []);
  const resetFilters = useCallback(() => update({ ...emptyFilters, q: "" }), [update]);
  const selectedCity = cities.find((city) => city.id === cityId) ?? null;
  const chooseCity = useCallback((city: City) => {
    localStorage.setItem("cars24.cityId", city.id);
    localStorage.setItem("cars24.pricingRegion", city.pricingRegionId);
    if (city.id === cityId) return;
    setCityId(city.id); setSearch(initialSearch); setResponse(null); setSelectedCar(null);
    setLoading(true); setFiltersOpen(false);
  }, [cityId]);
  const applied = getFilters(search);
  const filterKey = JSON.stringify(applied);
  const filterCount = Object.values(applied).reduce((total, value) => total + (Array.isArray(value) ? value.length : Number(!!value)), 0);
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
  const renderCards = (items: CarSearchItem[]) => <div className="grid gap-4 sm:grid-cols-2 2xl:grid-cols-3">{items.map((item) => <CarCard key={item.car.id} item={item} saved={savedIds.includes(item.car.id)} regionId={selectedCity?.pricingRegionId ?? ""} regionConfirmed
    onSave={() => save(item.car)} onBook={() => { setSelectedCar(item.car); window.scrollTo({ top: 0, behavior: "smooth" }); }} />)}</div>;

  if (!cityReady || !stateReady) {
    return <>
      <MarketplaceNav active="/buy-car" />
      <main aria-label="Loading city search" aria-busy="true" className="mx-auto flex w-full max-w-7xl flex-col gap-6 px-4 py-10 sm:px-6 lg:px-8">
        <Skeleton className="h-12 w-64 max-w-full rounded-xl" />
        <Skeleton className="h-20 rounded-2xl" />
      </main>
    </>;
  }

  if (!selectedCity) {
    return <>
      <MarketplaceNav active="/buy-car" />
      <main className="mx-auto flex min-h-[65dvh] w-full max-w-2xl items-center px-4 py-12">
        <Card className="w-full rounded-2xl shadow-none">
          <CardContent className="flex flex-col gap-5 p-6 sm:p-10">
            <div className="flex size-12 items-center justify-center rounded-xl bg-primary/10 text-primary"><MapPin aria-hidden="true" /></div>
            <div>
              <h1 className="text-3xl font-bold tracking-tight">Find used cars near you</h1>
              <p className="mt-2 text-muted-foreground">Choose a city to see local listings and prices.</p>
            </div>
            {error ? (
              <Alert variant="destructive"><AlertDescription>Couldn’t load supported cities. <Button variant="link" onClick={() => window.location.reload()}>Try again</Button></AlertDescription></Alert>
            ) : <CitySelector cities={cities} value={cityId} onSelect={chooseCity} />}
            <p className="text-sm text-muted-foreground">If you use your location, we use it once to suggest a city.</p>
          </CardContent>
        </Card>
      </main>
    </>;
  }

  const total = response?.exactMatchTotal ?? 0;
  const hasCriteria = chips.length > 0;
  function applyFilters(values: FilterValues) {
    update(values);
    setFiltersOpen(false);
  }

  return <>
    <MarketplaceNav active="/buy-car" />
    <main className="flex-1 bg-muted/45">
      <div className="mx-auto flex w-full max-w-7xl flex-col gap-6 px-4 py-7 sm:px-6 sm:py-10 lg:px-8">
        <header className="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
          <div>
            <h1 className="text-3xl font-bold tracking-tight sm:text-4xl">Used cars in {selectedCity.name}</h1>
            <p className="mt-2 text-sm text-muted-foreground sm:text-base">Search local listings by model, budget and more.</p>
          </div>
          <div className="w-full sm:w-64 sm:shrink-0"><CitySelector cities={cities} value={cityId} onSelect={chooseCity} /></div>
        </header>

        <PredictiveCarSearch key={cityId} cityId={cityId} value={search.q} onValueChange={(q) => update({ q })} onSubmit={(q) => update({ q })}
        />

        {selectedCar && <BookingForm key={selectedCar.id} car={selectedCar} regionId={selectedCity.pricingRegionId} regionConfirmed onClose={() => setSelectedCar(null)} />}

        <div className="grid items-start gap-6 lg:grid-cols-[18.5rem_minmax(0,1fr)]">
          <aside aria-label="Car filters" className="hidden lg:sticky lg:top-5 lg:block">
            <Card className="max-h-[calc(100dvh-2.5rem)] overflow-hidden">
              <CardHeader>
                <CardTitle className="flex items-center gap-2">
                  <SlidersHorizontal className="size-4 text-primary" aria-hidden="true" />
                  Filters
                  {filterCount > 0 && <Badge variant="secondary">{filterCount}</Badge>}
                </CardTitle>
              </CardHeader>
              <CarSearchFilters key={cityId + filterKey} applied={applied} facets={response?.filters ?? null} onApply={applyFilters} />
            </Card>
          </aside>

          <div className="flex min-w-0 flex-col gap-5">
            <section aria-label="Search results" aria-busy={loading} className="flex min-w-0 flex-col gap-4">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <p className="font-semibold tabular-nums" aria-live="polite">
                  {error ? "Search unavailable" : loading && !response ? "Finding cars…" : total + (total === 1 ? " car found" : " cars found")}
                </p>
                <div className="flex flex-wrap items-center gap-2">
                  <Sheet open={filtersOpen} onOpenChange={setFiltersOpen}>
                    <SheetTrigger asChild>
                      <Button variant="outline" className="lg:hidden">
                        <SlidersHorizontal data-icon="inline-start" aria-hidden="true" /> Filters
                        {filterCount > 0 && <Badge variant="secondary">{filterCount}</Badge>}
                      </Button>
                    </SheetTrigger>
                    <SheetContent side="right">
                      <SheetHeader className="shrink-0 pr-16">
                        <SheetTitle>Filter cars</SheetTitle>
                        <SheetDescription>Refine listings in {selectedCity.name}.</SheetDescription>
                      </SheetHeader>
                      <CarSearchFilters key={cityId + filterKey} applied={applied} facets={response?.filters ?? null} onApply={applyFilters} />
                    </SheetContent>
                  </Sheet>
                  <NativeSelect aria-label="Sort by" value={search.sort} onChange={(event) => update({ sort: event.target.value })}>
                    <option value="relevance">Relevance</option>
                    <option value="newest">Newest</option>
                    <option value="price-asc">Price low to high</option>
                    <option value="price-desc">Price high to low</option>
                  </NativeSelect>
                </div>
              </div>

              {hasCriteria && (
                <div className="flex flex-wrap items-center gap-2" aria-label="Active filters">
                  {chips.map((chip) => (
                    <Button key={chip.key} variant="outline" className="max-w-full" aria-label={"Remove " + chip.label} onClick={chip.remove}>
                      <span className="truncate">{chip.label}</span><X data-icon="inline-end" aria-hidden="true" />
                    </Button>
                  ))}
                  <Button variant="ghost" onClick={resetFilters}>Clear all</Button>
                </div>
              )}
              {error && <Alert variant="destructive"><AlertDescription>{error}</AlertDescription><Button variant="outline" className="mt-2 w-fit" onClick={() => setRefresh((value) => value + 1)}>Try again</Button></Alert>}
              {loading && !error && <div className="grid gap-4 sm:grid-cols-2 2xl:grid-cols-3" aria-hidden="true">
                {[0, 1].map((item) => <Skeleton key={item} className="h-80 rounded-2xl bg-card" />)}
              </div>}
              {!loading && !error && response && (response.results.length > 0 ? renderCards(response.results) : (
                <Empty className="rounded-2xl border border-solid bg-card px-5 py-12 sm:py-16">
                  <EmptyHeader>
                    <EmptyMedia variant="icon"><CarFront aria-hidden="true" /></EmptyMedia>
                    <EmptyTitle>{hasCriteria ? "No cars match your search" : "No listings in " + selectedCity.name}</EmptyTitle>
                    <EmptyDescription>{hasCriteria ? "Remove a filter or try a different search to see more cars." : "Choose another city to see what’s available nearby."}</EmptyDescription>
                  </EmptyHeader>
                  {hasCriteria && <EmptyContent><Button variant="outline" onClick={resetFilters}>Clear filters</Button></EmptyContent>}
                </Empty>
              ))}
              {!loading && !error && response && response.totalPages > 1 && (
                <nav aria-label="Search result pages" className="flex flex-wrap items-center justify-center gap-3">
                  <Button variant="outline" disabled={search.page <= 1} onClick={() => update({ page: search.page - 1 })}><ChevronLeft data-icon="inline-start" aria-hidden="true" /> Previous</Button>
                  <span className="text-sm">Page {response.page} of {response.totalPages}</span>
                  <Button variant="outline" disabled={search.page >= response.totalPages} onClick={() => update({ page: search.page + 1 })}>Next <ChevronRight data-icon="inline-end" aria-hidden="true" /></Button>
                </nav>
              )}
            </section>
            {!loading && !error && response && response.similarCars.length > 0 && (
              <section aria-labelledby="similar-cars-heading" className="flex flex-col gap-4 border-t pt-6">
                <div>
                  <h2 id="similar-cars-heading" className="text-xl font-bold">Similar cars</h2>
                  <p className="mt-1 text-sm text-muted-foreground">These match your budget and may differ in year or kilometres driven.</p>
                </div>
                {renderCards(response.similarCars)}
              </section>
            )}
            <FacilitiesPanel city={selectedCity} />
          </div>
        </div>
      </div>
    </main>
  </>;
}

