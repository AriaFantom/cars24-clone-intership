"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { Button } from "@/components/ui/button";
import { MarketplaceNav } from "@/components/marketplace/marketplace-nav";
import { PredictiveCarSearch } from "@/components/marketplace/predictive-car-search";
import { CitySelector } from "@/components/marketplace/city-selector";
import { api, type City, type CityCatalog } from "@/lib/api";

export function SiteHeader() {
  const [search, setSearch] = useState("");
  const [cities, setCities] = useState<City[]>([]);
  const [cityId, setCityId] = useState("");
  const router = useRouter();
  useEffect(() => {
    api<CityCatalog>("/api/locations/cities").then((catalog) => {
      setCities(catalog.cities);
      const stored = localStorage.getItem("cars24.cityId") ?? "";
      if (catalog.cities.some((city) => city.id === stored)) setCityId(stored);
    }).catch(() => {});
  }, []);
  const selectCity = (city: City) => { setCityId(city.id); localStorage.setItem("cars24.cityId", city.id); localStorage.setItem("cars24.pricingRegion", city.pricingRegionId); };
  const findCars = (value: string) => {
    if (!cityId) return;
    const params = new URLSearchParams({ cityId }); if (value) params.set("q", value);
    router.push(`/buy-car?${params}`);
  };

  return (
    <MarketplaceNav active="/">
      <div className="border-t">
        <div className="mx-auto grid max-w-7xl gap-3 px-4 py-3 sm:grid-cols-[minmax(0,14rem)_minmax(0,1fr)_auto] sm:items-center sm:px-6 lg:px-8">
          <CitySelector cities={cities} value={cityId} onSelect={selectCity} />
          <PredictiveCarSearch
            cityId={cityId}
            value={search}
            onValueChange={setSearch}
            onSubmit={findCars}
            submitOnSelect
            label="Search used cars"
            placeholder={cityId ? "Search used cars" : "Choose a city to search"}
          />
          <Button variant="outline" asChild className="hidden sm:inline-flex">
            <Link href="#new-cars">New cars</Link>
          </Button>
        </div>
      </div>
    </MarketplaceNav>
  );
}
