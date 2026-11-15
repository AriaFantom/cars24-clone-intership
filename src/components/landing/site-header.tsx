"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { CarFront, Menu, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { PredictiveCarSearch } from "@/components/marketplace/predictive-car-search";
import { CitySelector } from "@/components/marketplace/city-selector";
import { api, type City, type CityCatalog } from "@/lib/api";

const navItems = [
  { label: "Buy used car", href: "/buy-car" },
  { label: "Sell car", href: "/sell-car" },
  { label: "New cars", href: "#new-cars" },
  { label: "Dashboard", href: "/dashboard" },
];

export function SiteHeader() {
  const [menuOpen, setMenuOpen] = useState(false);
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
    setMenuOpen(false);
    const params = new URLSearchParams({ cityId }); if (value) params.set("q", value);
    router.push(`/buy-car?${params}`);
  };

  return (
    <header className="relative z-30 bg-primary text-primary-foreground">
      <div className="mx-auto flex max-w-7xl items-center gap-3 px-4 py-3 sm:gap-6 sm:px-6 lg:px-8">
        <Link
          href="#top"
          className="flex shrink-0 items-center gap-1.5 text-xl font-black tracking-tight"
          aria-label="Cars24 home"
        >
          <span className="flex size-8 items-center justify-center rounded-lg bg-primary-foreground text-primary">
            <CarFront className="size-5" aria-hidden="true" />
          </span>
          Cars24
        </Link>
        <CitySelector cities={cities} value={cityId} onSelect={selectCity} compact />
        <PredictiveCarSearch
          cityId={cityId}
          value={search}
          onValueChange={setSearch}
          onSubmit={findCars}
          submitOnSelect
          label="Search used cars"
          placeholder="Search used cars"
          className="ml-auto hidden w-full max-w-xl sm:block"
          inputClassName="h-10 rounded-full border-0 bg-background text-foreground"
        />
        <Button
          variant="secondary"
          size="icon"
          className="ml-auto sm:hidden"
          aria-label={menuOpen ? "Close menu" : "Open menu"}
          aria-expanded={menuOpen}
          onClick={() => setMenuOpen(!menuOpen)}
        >
          {menuOpen ? <X /> : <Menu />}
        </Button>
      </div>
      <nav
        aria-label="Primary navigation"
        className="hidden border-t border-primary-foreground/15 md:block"
      >
        <div className="mx-auto flex max-w-7xl items-center gap-7 px-6 py-2.5 text-sm font-medium lg:px-8">
          {navItems.map((item) => (
            <Link
              key={item.href}
              href={item.href}
              className="rounded-sm transition-opacity hover:opacity-70 focus-visible:outline-2 focus-visible:outline-offset-4 focus-visible:outline-primary-foreground"
            >
              {item.label}
            </Link>
          ))}
        </div>
      </nav>
      {menuOpen && (
        <nav
          aria-label="Mobile navigation"
          className="space-y-1 border-t border-primary-foreground/15 px-4 py-3 md:hidden"
        >
          <PredictiveCarSearch
            cityId={cityId}
            value={search}
            onValueChange={setSearch}
            onSubmit={findCars}
            submitOnSelect
            label="Search used cars"
            placeholder="Search used cars"
            className="mb-3 sm:hidden"
            inputClassName="bg-background text-foreground"
          />
          {navItems.map((item) => (
            <Link
              key={item.href}
              href={item.href}
              onClick={() => setMenuOpen(false)}
              className="block rounded-md px-3 py-2 text-sm hover:bg-primary-foreground/10"
            >
              {item.label}
            </Link>
          ))}
        </nav>
      )}
    </header>
  );
}
