"use client";

import { useState } from "react";
import Link from "next/link";
import { CarFront, ChevronDown, MapPin, Menu, Search, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";

const navItems = [
  { label: "Buy used car", href: "/buy-car" },
  { label: "Sell car", href: "/sell-car" },
  { label: "New cars", href: "#new-cars" },
  { label: "Dashboard", href: "/dashboard" },
];

export function SiteHeader() {
  const [menuOpen, setMenuOpen] = useState(false);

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
        <div className="relative ml-auto hidden w-full max-w-xl sm:block">
          <Search
            className="absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground"
            aria-hidden="true"
          />
          <Input
            aria-label="Search cars and services"
            placeholder="Search cars and services"
            className="h-10 rounded-full border-0 bg-background pl-9 text-foreground"
          />
        </div>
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
          <div className="relative mb-3 sm:hidden">
            <Search className="absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              aria-label="Search cars and services"
              placeholder="Search cars and services"
              className="bg-background pl-9 text-foreground"
            />
          </div>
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
