"use client";

import Link from "next/link";
import { ArrowRight, CarFront, Home, Search, Tag } from "lucide-react";
import { Button } from "@/components/ui/button";
import { ImagePlaceholder } from "./image-placeholder";
import { generatedImages } from "@/lib/car-images";

const quickLinks = [
  { label: "Home", href: "#top", icon: Home },
  { label: "Buy used car", href: "/buy-car", icon: CarFront },
  { label: "Sell car", href: "/sell-car", icon: Tag },
  { label: "New cars", href: "#new-cars", icon: Search },
];

export function HeroSection() {
  return (
    <>
      <section
        id="top"
        className="overflow-hidden bg-primary text-primary-foreground"
      >
        <div className="mx-auto grid min-h-[390px] max-w-7xl items-center gap-8 px-4 pb-20 pt-14 sm:px-6 md:grid-cols-[0.9fr_1.1fr] md:pb-28 lg:px-8">
          <div className="min-w-0 max-w-lg">
            <p className="mb-3 text-sm font-semibold uppercase tracking-[0.18em] text-primary-foreground/70">
              A better way to drive
            </p>
            <h1 className="text-4xl font-extrabold leading-[1.08] tracking-tight sm:text-5xl lg:text-6xl">
              Buy and sell cars with confidence.
            </h1>
            <p className="mt-5 max-w-md text-base leading-relaxed text-primary-foreground/80 sm:text-lg">
              Explore quality used cars, sell yours with ease, and find
              everything you need for the road ahead.
            </p>
            <Button
              variant="secondary"
              size="lg"
              className="mt-7 rounded-full px-6"
              asChild
            >
              <Link href="/buy-car">
                Explore cars <ArrowRight className="size-4" />
              </Link>
            </Button>
          </div>
          <div className="relative min-w-0 aspect-video">
            <div
              className="absolute -inset-8 rounded-[4rem] border border-primary-foreground/15"
              aria-hidden="true"
            />
            <ImagePlaceholder
              label="Happy drive hero"
              src={generatedImages.hero}
              alt="Silver-blue SUV driving on a scenic road at sunrise"
              priority
              sizes="(max-width: 768px) 92vw, 55vw"
              className="relative h-full min-h-0 rounded-[2.5rem] ring-1 ring-primary-foreground/20"
            />
          </div>
        </div>
      </section>
      <div className="relative z-10 mx-auto -mt-12 max-w-5xl px-4 sm:px-6">
        <nav
          aria-label="Explore services"
          className="grid grid-cols-2 gap-1 rounded-2xl border border-border bg-card p-2 shadow-lg sm:grid-cols-4 sm:p-3"
        >
          {quickLinks.map(({ label, href, icon: Icon }) => (
            <Link
              key={href}
              href={href}
              className="flex min-h-20 flex-col items-center justify-center gap-2 rounded-xl px-1 text-center text-xs font-semibold text-card-foreground transition-colors hover:bg-muted focus-visible:outline-2 focus-visible:outline-primary sm:text-sm"
            >
              <Icon
                className="size-6 text-primary"
                strokeWidth={1.8}
                aria-hidden="true"
              />
              {label}
            </Link>
          ))}
        </nav>
      </div>
    </>
  );
}
