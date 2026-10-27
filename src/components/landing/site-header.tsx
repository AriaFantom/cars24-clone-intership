"use client";

import { useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { CarFront, Menu, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { PredictiveCarSearch } from "@/components/marketplace/predictive-car-search";

const navItems = [
  { label: "Buy used car", href: "/buy-car" },
  { label: "Sell car", href: "/sell-car" },
  { label: "New cars", href: "#new-cars" },
  { label: "Dashboard", href: "/dashboard" },
];

export function SiteHeader() {
  const [menuOpen, setMenuOpen] = useState(false);
  const [search, setSearch] = useState("");
  const router = useRouter();
  const findCars = (value: string) => {
    setMenuOpen(false);
    router.push(value ? `/buy-car?q=${encodeURIComponent(value)}` : "/buy-car");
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
        <PredictiveCarSearch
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
