"use client";

import Link from "next/link";
import {
  CarFront,
  Globe2,
  MapPin,
  MessageCircle,
  Share2,
  ShieldCheck,
} from "lucide-react";

const footerGroups = [
  {
    title: "Explore",
    links: [
      { label: "Buy used car", href: "/buy-car" },
      { label: "Sell your car", href: "/sell-car" },
      { label: "Your dashboard", href: "/dashboard" },
    ],
  },
];

export function SiteFooter() {
  return (
    <footer className="border-t bg-muted/40">
      <div className="mx-auto grid max-w-7xl gap-10 px-4 py-12 sm:px-6 md:grid-cols-[1.5fr_1fr] lg:px-8">
        <div>
          <Link
            href="#top"
            className="inline-flex items-center gap-2 text-xl font-black tracking-tight text-primary"
          >
            <CarFront className="size-7" /> Cars24
          </Link>
          <p className="mt-3 max-w-xs text-sm font-medium leading-relaxed">
            Better drives, better lives.
          </p>
          <p className="mt-5 flex items-start gap-2 text-xs leading-relaxed text-muted-foreground">
            <MapPin className="mt-0.5 size-4 shrink-0" /> West Bengal,
            India
          </p>
          <p className="mt-3 flex items-center gap-2 text-xs text-muted-foreground">
            <ShieldCheck className="size-4" /> Your journey matters
          </p>
        </div>
        {footerGroups.map((group) => (
          <div key={group.title}>
            <h2 className="mb-4 text-sm font-semibold">{group.title}</h2>
            <ul className="space-y-3">
              {group.links.map((link) => (
                <li key={link.label}>
                  <Link
                    href={link.href}
                    className="text-sm text-muted-foreground hover:text-foreground"
                  >
                    {link.label}
                  </Link>
                </li>
              ))}
            </ul>
          </div>
        ))}
      </div>
      <div className="border-t">
        <div className="mx-auto flex max-w-7xl flex-wrap items-center justify-between gap-4 px-4 py-5 text-xs text-muted-foreground sm:px-6 lg:px-8">
          <span>
            © {new Date().getFullYear()} Cars24 Clone made By Priyanshu.
          </span>
        </div>
      </div>
    </footer>
  );
}
