"use client";

import Link from "next/link";
import {
  ArrowRight,
  CarFront,
  CheckCircle2,
  ClipboardCheck,
  IndianRupee,
  KeyRound,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { ListingForm } from "./listing-form";
import { ImagePlaceholder } from "@/components/landing/image-placeholder";
import { MarketplaceNav } from "./marketplace-nav";
import { generatedImages } from "@/lib/car-images";

const steps = [
  {
    title: "Tell us about your car",
    description: "Add your car details and asking price.",
    icon: CarFront,
  },
  {
    title: "Set your asking price",
    description: "Choose the price you want buyers to see.",
    icon: IndianRupee,
  },
  {
    title: "Move ahead with ease",
    description: "Keep track of your listing from your dashboard.",
    icon: KeyRound,
  },
];

export function SellCarExperience() {
  return (
    <>
      <MarketplaceNav active="/sell-car" brand />
      <main>
        <section className="bg-primary text-primary-foreground">
          <div className="mx-auto grid w-full max-w-7xl gap-8 px-4 py-10 sm:px-6 lg:min-h-[570px] lg:grid-cols-[minmax(0,1fr)_minmax(0,0.85fr)_350px] lg:items-center lg:gap-6 lg:px-8">
            <div className="min-w-0 lg:py-10">
              <p className="mb-4 text-sm font-semibold uppercase tracking-[0.16em] text-primary-foreground/70">
                Sell your car
              </p>
              <h1 className="max-w-xl text-4xl font-bold leading-tight tracking-tight sm:text-5xl">
                Sell your car online at the best price.
              </h1>
              <p className="mt-6 text-lg font-medium text-primary-foreground/85">
                A simple start to your next journey.
              </p>
              <div className="mt-8 flex items-center gap-3 text-sm text-primary-foreground/80">
                <CheckCircle2 className="size-5" /> Easy details, clear next
                steps
              </div>
            </div>
            <ImagePlaceholder
              label="Car handover photo"
              icon={KeyRound}
              src={generatedImages.handover}
              alt="Customer receiving car keys at a professional vehicle center"
              sizes="(max-width: 1024px) 92vw, 30vw"
              className="aspect-[3/2] h-auto min-h-0 w-full ring-1 ring-primary-foreground/20"
            />
            <ListingForm />
          </div>
        </section>
        <section className="mx-auto max-w-7xl px-4 py-16 sm:px-6 lg:px-8">
          <div className="mb-6 flex flex-wrap items-end justify-between gap-4">
            <div>
              <p className="text-sm font-semibold text-primary">How it works</p>
              <h2 className="mt-1 text-2xl font-bold tracking-tight sm:text-3xl">
                Three steps toward your next move
              </h2>
            </div>
            <Button variant="outline" asChild>
              <Link href="/dashboard">
                See your dashboard <ArrowRight className="size-4" />
              </Link>
            </Button>
          </div>
          <div className="grid gap-4 md:grid-cols-3">
            {steps.map(({ title, description, icon: Icon }, index) => (
              <Card key={title} className="rounded-2xl shadow-none">
                <CardContent>
                  <div className="mb-5 flex items-center justify-between">
                    <span className="flex size-10 items-center justify-center rounded-xl bg-muted text-primary">
                      <Icon className="size-5" />
                    </span>
                    <span className="text-sm font-semibold text-muted-foreground">
                      0{index + 1}
                    </span>
                  </div>
                  <h3 className="font-semibold">{title}</h3>
                  <p className="mt-2 text-sm leading-relaxed text-muted-foreground">
                    {description}
                  </p>
                </CardContent>
              </Card>
            ))}
          </div>
        </section>
        <section className="mx-auto max-w-7xl px-4 pb-16 sm:px-6 lg:px-8">
          <div className="flex flex-wrap items-center gap-3 rounded-2xl border bg-muted/50 p-5 text-sm">
            <ClipboardCheck className="size-5 text-primary" />
            <span className="flex-1">
              Already started selling? Your listings appear in your dashboard.
            </span>
            <Button variant="link" asChild>
              <Link href="/dashboard">
                Open dashboard <ArrowRight className="size-4" />
              </Link>
            </Button>
          </div>
        </section>
      </main>
    </>
  );
}
