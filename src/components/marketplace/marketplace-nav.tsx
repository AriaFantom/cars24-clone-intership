"use client";

import { useState } from "react";
import Link from "next/link";
import { CarFront, MapPin, Menu, Search, UserRound, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { NotificationCenter } from "./notification-center";

const links = [
  { label: "Home", href: "/" },
  { label: "Buy used car", href: "/buy-car" },
  { label: "Sell car", href: "/sell-car" },
  { label: "Dashboard", href: "/dashboard" },
];

export function MarketplaceNav({
  active,
  brand = false,
}: {
  active: string;
  brand?: boolean;
}) {
  const [open, setOpen] = useState(false);

  return (
    <header
      className={
        brand
          ? "relative z-20 bg-primary text-primary-foreground"
          : "relative z-20 border-b bg-background text-foreground"
      }
    >
      {brand && (
        <div className="border-b border-primary-foreground/15">
          <div className="mx-auto flex max-w-7xl items-center justify-end gap-1 px-4 py-1.5 text-xs sm:px-6 lg:px-8">
            <MapPin className="size-3" /> India
          </div>
        </div>
      )}
      <div className="mx-auto flex max-w-7xl items-center gap-5 px-4 py-4 sm:px-6 lg:px-8">
        <Link
          href="/"
          className="flex shrink-0 items-center gap-1.5 text-xl font-black tracking-tight"
          aria-label="Cars24 home"
        >
          <span
            className={
              brand
                ? "flex size-8 items-center justify-center rounded-lg bg-primary-foreground text-primary"
                : "flex size-8 items-center justify-center rounded-lg bg-primary text-primary-foreground"
            }
          >
            <CarFront className="size-5" />
          </span>
          Cars24
        </Link>
        {brand && (
          <div className="relative ml-auto hidden w-full max-w-lg md:block">
            <Search className="absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              aria-label="Search"
              placeholder="Search"
              className="rounded-full border-0 bg-background pl-9 text-foreground"
            />
          </div>
        )}
        <nav
          aria-label="Primary navigation"
          className="ml-auto hidden items-center gap-1 md:flex"
        >
          {links.map((link) => (
            <Button
              key={link.href}
              variant="ghost"
              size="sm"
              className={
                active === link.href
                  ? brand
                    ? "bg-primary-foreground/15 hover:bg-primary-foreground/20 hover:text-primary-foreground"
                    : "bg-muted text-primary"
                  : brand
                    ? "hover:bg-primary-foreground/15 hover:text-primary-foreground"
                    : ""
              }
              asChild
            >
              <Link
                href={link.href}
                aria-current={active === link.href ? "page" : undefined}
              >
                {link.label}
              </Link>
            </Button>
          ))}
        </nav>
        <NotificationCenter />
        <Button
          variant={brand ? "secondary" : "outline"}
          size="sm"
          className="ml-auto hidden md:inline-flex"
          asChild
        >
          <Link href="/dashboard">
            <UserRound className="size-4" /> My account
          </Link>
        </Button>
        <Button
          variant={brand ? "secondary" : "outline"}
          size="icon"
          className="ml-auto md:hidden"
          aria-label={open ? "Close menu" : "Open menu"}
          aria-expanded={open}
          onClick={() => setOpen(!open)}
        >
          {open ? <X /> : <Menu />}
        </Button>
      </div>
      {open && (
        <nav
          aria-label="Mobile navigation"
          className={
            brand
              ? "space-y-1 border-t border-primary-foreground/15 px-4 pb-4 md:hidden"
              : "space-y-1 border-t px-4 pb-4 md:hidden"
          }
        >
          {links.map((link) => (
            <Link
              key={link.href}
              href={link.href}
              className={
                brand
                  ? "block rounded-md px-3 py-2 text-sm hover:bg-primary-foreground/10"
                  : "block rounded-md px-3 py-2 text-sm hover:bg-muted"
              }
              onClick={() => setOpen(false)}
            >
              {link.label}
            </Link>
          ))}
        </nav>
      )}
    </header>
  );
}
