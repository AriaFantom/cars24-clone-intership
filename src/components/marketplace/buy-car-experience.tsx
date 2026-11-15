"use client";

import { useEffect, useMemo, useState } from "react";
import {
  CarFront,
  ChevronDown,
  Heart,
  MapPin,
  Search,
  ShieldCheck,
  SlidersHorizontal,
  Sparkles,
  X,
} from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { NativeSelect } from "@/components/ui/native-select";
import { ImagePlaceholder } from "@/components/landing/image-placeholder";
import { formatRupees } from "@/lib/demo-cars";
import { api, errorMessage, type Car, type PricingContext, type PricingRegion, type User } from "@/lib/api";
import { BookingForm } from "./booking-form";
import { MarketplaceNav } from "./marketplace-nav";
import { carFallbackImage } from "@/lib/car-images";
import { MaintenancePanel } from "./maintenance-panel";
import { ListingActions } from "./listing-actions";
import { RegionalPricePanel } from "./regional-price-panel";

const brands = [
  "Maruti Suzuki",
  "Hyundai",
  "Tata",
  "Honda",
  "Mahindra",
  "Renault",
];
const promotions = [
  {
    title: "Every detail checked",
    detail: "Explore cars with clear information.",
    icon: ShieldCheck,
  },
  {
    title: "Find your perfect fit",
    detail: "Compare models for every budget.",
    icon: CarFront,
  },
  {
    title: "Your next drive awaits",
    detail: "Mark favourites while you browse this page.",
    icon: Sparkles,
  },
];

function CarCard({
  car,
  saved,
  onSave,
  onBook,
  regionId,
  regionConfirmed,
}: {
  car: Car;
  saved: boolean;
  onSave: () => Promise<void>;
  onBook: () => void;
  regionId: string;
  regionConfirmed: boolean;
}) {
  const [saveStatus, setSaveStatus] = useState("");
  return (
    <Card id={`car-${car.id}`} className="overflow-hidden rounded-2xl py-0 shadow-sm">
      <div className="relative aspect-video bg-muted/40 p-3">
        <ImagePlaceholder
          label={`${car.brand} ${car.model} photo`}
          src={carFallbackImage(car)}
          alt={`Representative image for ${car.brand} ${car.model}`}
          fit="contain"
          className="h-full"
        />
        <Button
          variant="outline"
          size="icon-sm"
          className="absolute right-5 top-5 rounded-full"
          aria-label={
            saved ? `Remove ${car.model} from saved cars` : `Save ${car.model}`
          }
          aria-pressed={saved}
          onClick={() => void onSave().catch((error) => setSaveStatus(errorMessage(error)))}
        >
          <Heart className={saved ? "fill-primary text-primary" : ""} />
        </Button>
      </div>
      <CardContent className="flex flex-1 flex-col gap-3 p-4">
        <div>
          <Badge className="mb-2">{car.category}</Badge>
          <h3 className="font-semibold leading-tight">
            {car.specs.year} {car.brand} {car.model}
          </h3>
          <p className="mt-1 text-xs text-muted-foreground">{car.variant}</p>
        </div>
        <div className="flex flex-wrap gap-1.5 text-xs text-muted-foreground">
          {[
            `${car.specs.km.toLocaleString()} km`,
            car.specs.fuel,
            car.specs.transmission,
          ].map((fact) => (
            <span key={fact} className="rounded-md bg-muted px-2 py-1">
              {fact}
            </span>
          ))}
        </div>
        <div className="mt-auto border-t pt-3">
          <strong className="text-xl">{formatRupees(car.pricing?.effectivePrice ?? car.price)}</strong>
          {car.pricing?.automationEnabled && car.pricing.effectivePrice !== car.price &&
            <p className="text-xs text-muted-foreground">Base price {formatRupees(car.price)}</p>}
          <p className="mt-2 flex items-center gap-1 text-xs text-muted-foreground">
            <MapPin className="size-3.5" />
            {car.location}
          </p>
        </div>
        <MaintenancePanel car={car} />
        <RegionalPricePanel pricing={car.pricing} />
        <ListingActions car={car} regionId={regionId || car.pricing?.regionId || ""} regionConfirmed={regionConfirmed || car.pricing?.regionSource === "listing"} />
        {saveStatus && <p role="status" className="text-xs">{saveStatus}</p>}
        <Button onClick={onBook}>Book / test drive</Button>
      </CardContent>
    </Card>
  );
}

export function BuyCarExperience() {
  const [query, setQuery] = useState("");
  const [brand, setBrand] = useState("");
  const [maxPrice, setMaxPrice] = useState("");
  const [category, setCategory] = useState("");
  const [sortLowFirst, setSortLowFirst] = useState(false);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [savedIds, setSavedIds] = useState<string[]>([]);
  const [signedIn, setSignedIn] = useState(false);
  const [regions, setRegions] = useState<PricingRegion[]>([]);
  const [regionId, setRegionId] = useState("");
  const [regionConfirmed, setRegionConfirmed] = useState(false);
  const [regionReady, setRegionReady] = useState(false);
  const [regionSource, setRegionSource] = useState("none");

  const [inventory, setInventory] = useState<Car[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [refresh, setRefresh] = useState(0);
  const [selectedCar, setSelectedCar] = useState<Car | null>(null);
  useEffect(() => {
    let active = true;
    const stored = localStorage.getItem("cars24.pricingRegion") ?? "";
    api<{ regions: PricingRegion[] }>("/api/pricing/regions").then(async (catalog) => {
      const validStored = catalog.regions.some((region) => region.id === stored) ? stored : "";
      if (stored && !validStored) localStorage.removeItem("cars24.pricingRegion");
      const context = await api<PricingContext>(`/api/pricing/context${validStored ? `?regionId=${encodeURIComponent(validStored)}` : ""}`);
      if (!active) return;
      setRegions(catalog.regions); setRegionId(context.region.id ?? "");
      setRegionSource(context.region.source);
      setRegionConfirmed(Boolean(validStored) || !context.region.confirmationRequired);
    }).catch((error) => { if (active) setError(errorMessage(error)); })
      .finally(() => { if (active) setRegionReady(true); });
    return () => { active = false; };
  }, []);
  useEffect(() => {
    if (!regionReady) return;
    let active = true;
    queueMicrotask(() => { if (active) setLoading(true); });
    api<Car[]>(`/api/cars${regionId ? `?regionId=${encodeURIComponent(regionId)}` : ""}`)
      .then((data) => {
        if (active) {
          setInventory(data);
          setError("");
        }
      })
      .catch((error) => {
        if (active) setError(errorMessage(error));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [refresh, regionId, regionReady]);
  useEffect(() => {
    api<User>("/api/users/me").then(() => {
      setSignedIn(true);
      return api<string[]>("/api/marketplace/saved-cars");
    }).then(setSavedIds).catch(() => setSignedIn(false));
  }, []);

  const cars = useMemo(() => {
    const filtered = inventory.filter((car) => {
      const matchesQuery =
        `${car.specs.year} ${car.brand} ${car.model} ${car.variant}`
          .toLowerCase()
          .includes(query.toLowerCase());
      return (
        matchesQuery &&
        (!brand || car.brand === brand) &&
        (!maxPrice || (car.pricing?.effectivePrice ?? car.price) <= Number(maxPrice)) &&
        (!category || car.category === category)
      );
    });
    return sortLowFirst
      ? [...filtered].sort((a, b) => (a.pricing?.effectivePrice ?? a.price) - (b.pricing?.effectivePrice ?? b.price))
      : filtered;
  }, [inventory, brand, category, maxPrice, query, sortLowFirst]);

  const resetFilters = () => {
    setQuery("");
    setBrand("");
    setMaxPrice("");
    setCategory("");
  };

  return (
    <>
      <MarketplaceNav active="/buy-car" />
      <main className="mx-auto grid w-full max-w-7xl gap-6 px-4 py-8 sm:px-6 lg:grid-cols-[270px_minmax(0,1fr)] lg:px-8">
        <div className="lg:hidden">
          <Button
            variant="outline"
            onClick={() => setFiltersOpen(!filtersOpen)}
            aria-expanded={filtersOpen}
          >
            <SlidersHorizontal className="size-4" /> Filters{" "}
            <ChevronDown className="size-4" />
          </Button>
        </div>
        <aside
          aria-label="Car filters"
          className={filtersOpen ? "block" : "hidden lg:block"}
        >
          <Card className="rounded-2xl py-0 shadow-sm">
            <CardContent className="space-y-6 p-5">
              <div className="flex items-center justify-between">
                <h2 className="font-semibold">Filter cars</h2>
                <Button variant="ghost" size="xs" onClick={resetFilters}>
                  Clear all
                </Button>
              </div>
              <div className="space-y-2 border-t pt-5">
                <label htmlFor="max-price" className="text-sm font-semibold">
                  Maximum budget
                </label>
                <Input
                  id="max-price"
                  type="number"
                  min="0"
                  placeholder="e.g. 8,00,000"
                  value={maxPrice}
                  onChange={(event) => setMaxPrice(event.target.value)}
                />
                <p className="text-xs text-muted-foreground">
                  Enter an amount in rupees.
                </p>
              </div>
              <div className="space-y-3 border-t pt-5">
                <h3 className="text-sm font-semibold">Make & model</h3>
                <div className="flex flex-wrap gap-2">
                  {brands.map((name) => (
                    <Button
                      key={name}
                      variant={brand === name ? "default" : "outline"}
                      size="sm"
                      aria-pressed={brand === name}
                      onClick={() => setBrand(brand === name ? "" : name)}
                    >
                      {name}
                    </Button>
                  ))}
                </div>
              </div>
              <div className="space-y-3 border-t pt-5">
                <h3 className="text-sm font-semibold">Car category</h3>
                {["Cars24 owned", "Direct seller"].map((name) => (
                  <Button
                    key={name}
                    variant={category === name ? "secondary" : "ghost"}
                    className="w-full justify-start"
                    aria-pressed={category === name}
                    onClick={() => setCategory(category === name ? "" : name)}
                  >
                    {name}
                  </Button>
                ))}
              </div>
            </CardContent>
          </Card>
        </aside>
        <div className="min-w-0 space-y-7">
          <section className="rounded-2xl border bg-card p-4" aria-labelledby="pricing-location-heading">
            <div className="flex flex-wrap items-end gap-3">
              <label className="min-w-64 flex-1 text-sm font-medium" id="pricing-location-heading">
                Pricing region
                <NativeSelect className="mt-1 w-full" value={regionId}
                  onChange={(event) => {
                    const value = event.target.value; setRegionId(value); setRegionConfirmed(Boolean(value));
                    setRegionSource("selected");
                    if (value) localStorage.setItem("cars24.pricingRegion", value);
                    else localStorage.removeItem("cars24.pricingRegion");
                  }}>
                  <option value="">Use each listing’s region</option>
                  {regions.map((region) => <option key={region.id} value={region.id}>{region.name}</option>)}
                </NativeSelect>
              </label>
              {regionSource === "ip" && !regionConfirmed && <Button type="button" onClick={() => {
                setRegionConfirmed(true); if (regionId) localStorage.setItem("cars24.pricingRegion", regionId);
              }}>Confirm detected region</Button>}
            </div>
            <p className="mt-2 text-xs text-muted-foreground">Regional prices use transparent seasonal assumptions. IP location is approximate and always editable.</p>
          </section>
          <div className="relative">
            <Search className="absolute left-4 top-1/2 size-5 -translate-y-1/2 text-muted-foreground" />
            <Input
              value={query}
              onChange={(event) => setQuery(event.target.value)}
              placeholder="Search for your favourite cars"
              aria-label="Search used cars"
              className="h-12 rounded-xl pl-12 pr-10 shadow-sm"
            />
            {query && (
              <Button
                variant="ghost"
                size="icon-sm"
                className="absolute right-2 top-1/2 -translate-y-1/2"
                aria-label="Clear search"
                onClick={() => setQuery("")}
              >
                <X />
              </Button>
            )}
          </div>
          <div className="flex snap-x gap-3 overflow-x-auto pb-2 sm:grid sm:grid-cols-3 sm:overflow-visible sm:pb-0">
            {promotions.map(({ title, detail, icon: Icon }) => (
              <Card
                key={title}
                className="min-w-[80%] snap-start rounded-2xl bg-primary py-0 text-primary-foreground shadow-none sm:min-w-0"
              >
                <CardContent className="flex min-h-28 flex-col justify-between p-4">
                  <Icon className="size-6" />
                  <div>
                    <h2 className="text-sm font-semibold">{title}</h2>
                    <p className="mt-1 text-xs text-primary-foreground/75">
                      {detail}
                    </p>
                  </div>
                </CardContent>
              </Card>
            ))}
          </div>
          {selectedCar && (
            <BookingForm
              key={selectedCar.id}
              car={selectedCar}
              regionId={regionId || selectedCar.pricing?.regionId || ""}
              regionConfirmed={regionConfirmed || selectedCar.pricing?.regionSource === "listing"}
              onClose={() => setSelectedCar(null)}
            />
          )}
          {loading && <p role="status">Loading cars…</p>}
          {error && (
            <div role="alert" className="rounded-lg border p-4">
              <p>{error}</p>
              <Button
                className="mt-2"
                variant="outline"
                onClick={() => {
                  setLoading(true);
                  setRefresh(refresh + 1);
                }}
              >
                Try again
              </Button>
            </div>
          )}
          <section aria-labelledby="used-cars-heading" className="space-y-5">
            <div className="flex flex-wrap items-end justify-between gap-3">
              <div>
                <p className="mb-1 text-sm text-muted-foreground">
                  Explore with confidence
                </p>
                <h1
                  id="used-cars-heading"
                  className="text-2xl font-bold tracking-tight sm:text-3xl"
                >
                  Used cars in India
                </h1>
                <p className="mt-1 text-sm text-muted-foreground">
                  {cars.length} {cars.length === 1 ? "car" : "cars"} available
                </p>
              </div>
              <Button
                variant="outline"
                onClick={() => setSortLowFirst(!sortLowFirst)}
              >
                <SlidersHorizontal className="size-4" />
                {sortLowFirst ? "Price: low to high" : "Best match"}
              </Button>
            </div>
            {!loading &&
              !error &&
              (cars.length ? (
                <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
                  {cars.map((car) => (
                    <CarCard
                      key={car.id}
                      car={car}
                      regionId={regionId}
                      regionConfirmed={regionConfirmed}
                      onBook={() => {
                        setSelectedCar(car);
                        window.scrollTo({ top: 0, behavior: "smooth" });
                      }}
                      saved={savedIds.includes(car.id)}
                      onSave={async () => {
                        if (!signedIn) throw new Error("Please sign in to save cars and receive price alerts.");
                        const alreadySaved = savedIds.includes(car.id);
                        await api(`/api/marketplace/saved-cars/${car.id}${alreadySaved ? "/remove" : ""}`, {
                          method: "POST", body: alreadySaved ? undefined : JSON.stringify({ regionId: regionId || car.pricing?.regionId }),
                        });
                        setSavedIds((ids) => alreadySaved ? ids.filter((id) => id !== car.id) : [...ids, car.id]);
                      }}
                    />
                  ))}
                </div>
              ) : (
                <Card className="rounded-2xl text-center">
                  <CardContent>
                    <CarFront className="mx-auto mb-3 size-10 text-muted-foreground" />
                    <h2 className="font-semibold">
                      No cars match these filters
                    </h2>
                    <p className="mt-1 text-sm text-muted-foreground">
                      Try another make, search term, or budget.
                    </p>
                    <Button className="mt-4" onClick={resetFilters}>
                      Clear filters
                    </Button>
                  </CardContent>
                </Card>
              ))}
          </section>
        </div>
      </main>
    </>
  );
}
