"use client";

import { useEffect, useState, type ReactNode } from "react";
import Link from "next/link";
import { CarFront, Menu, UserRound } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle, SheetTrigger } from "@/components/ui/sheet";
import { NotificationCenter } from "./notification-center";

const links = [
  { label: "Home", href: "/" },
  { label: "Buy used car", href: "/buy-car" },
  { label: "Sell car", href: "/sell-car" },
  { label: "Dashboard", href: "/dashboard" },
];

export function MarketplaceNav({
  active,
  children,
}: {
  active: string;
  children?: ReactNode;
}) {
  const [open, setOpen] = useState(false);

  useEffect(() => {
    const desktop = window.matchMedia("(min-width: 48rem)");
    const closeOnDesktop = (event: MediaQueryListEvent) => {
      if (event.matches) setOpen(false);
    };
    desktop.addEventListener("change", closeOnDesktop);
    return () => desktop.removeEventListener("change", closeOnDesktop);
  }, []);

  return (
    <header className="relative z-20 border-b bg-background text-foreground">
      <div className="mx-auto flex min-h-[4.5rem] max-w-7xl items-center gap-3 px-4 py-2 sm:px-6 md:grid md:grid-cols-[1fr_auto_1fr] lg:gap-5 lg:px-8">
        <Link
          href="/"
          className="flex shrink-0 items-center gap-1.5 text-xl font-black tracking-tight"
          aria-label="Cars24 home"
        >
          <span className="flex size-9 items-center justify-center rounded-lg bg-primary text-primary-foreground">
            <CarFront className="size-5" aria-hidden="true" />
          </span>
          Cars24
        </Link>
        <nav
          aria-label="Primary navigation"
          className="hidden items-center gap-1 md:flex"
        >
          {links.map((link) => (
            <Button
              key={link.href}
              variant={active === link.href ? "secondary" : "ghost"}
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
        <div className="ml-auto flex items-center gap-2 text-foreground md:ml-0 md:justify-self-end">
          <NotificationCenter />
          <Button variant="outline" asChild>
            <Link href="/dashboard" aria-label="My account">
              <UserRound data-icon="inline-start" aria-hidden="true" /> <span className="hidden sm:inline">My account</span>
            </Link>
          </Button>
          <Sheet open={open} onOpenChange={setOpen}>
            <SheetTrigger asChild>
              <Button variant="outline" size="icon" className="md:hidden" aria-label="Open menu">
                <Menu aria-hidden="true" />
              </Button>
            </SheetTrigger>
            <SheetContent side="right">
              <SheetHeader className="pr-16">
                <SheetTitle>Cars24 menu</SheetTitle>
                <SheetDescription>Choose where to go.</SheetDescription>
              </SheetHeader>
              <nav aria-label="Mobile navigation" className="flex min-h-0 flex-col gap-1 overflow-y-auto p-3">
                {links.map((link) => (
                  <Button key={link.href} variant={active === link.href ? "secondary" : "ghost"} asChild className="justify-start">
                    <Link href={link.href} aria-current={active === link.href ? "page" : undefined} onClick={() => setOpen(false)}>
                      {link.label}
                    </Link>
                  </Button>
                ))}
              </nav>
            </SheetContent>
          </Sheet>
        </div>
      </div>
      {children}
    </header>
  );
}
