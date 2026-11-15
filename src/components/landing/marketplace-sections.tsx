"use client";

import { useRef } from "react";
import {
  CarFront,
  ChevronLeft,
  ChevronRight,
  HeartHandshake,
  IndianRupee,
  ShieldCheck,
  Tag,
  Wrench,
  type LucideIcon,
} from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { ImagePlaceholder } from "./image-placeholder";
import { generatedImages, trendingCarImage } from "@/lib/car-images";

type Tile = {
  title: string;
  subtitle?: string;
  badge?: string;
  icon?: LucideIcon;
  image: string;
  imageAlt: string;
  fit?: "cover" | "contain";
};

const carCategories: Tile[] = [
  { title: "All used cars", subtitle: "Find your next ride", icon: CarFront, image: generatedImages.valuation, imageAlt: "Used car undergoing an inspection", fit: "cover" },
  {
    title: "Budget used cars",
    subtitle: "Great value, every time",
    icon: IndianRupee,
    image: generatedImages.hatchback,
    imageAlt: "White compact budget hatchback",
  },
  {
    title: "Premium used cars",
    subtitle: "A little more to love",
    badge: "Popular",
    icon: ShieldCheck,
    image: generatedImages.sedan,
    imageAlt: "Midnight-blue premium sedan",
  },
  { title: "New cars", subtitle: "Meet the latest models", icon: CarFront, image: generatedImages.suv, imageAlt: "Modern silver compact SUV" },
];

const sellServices: Tile[] = [
  {
    title: "Sell your car",
    subtitle: "Get a fair offer",
    icon: HeartHandshake,
    image: generatedImages.handover,
    imageAlt: "Car key handover at a professional inspection bay",
  },
  {
    title: "Check car valuation",
    subtitle: "Know what it is worth",
    icon: IndianRupee,
    image: generatedImages.valuation,
    imageAlt: "Inspector evaluating a car with professional tools",
  },
  { title: "Scrap your car", subtitle: "An easy way to let go", icon: Wrench, image: generatedImages.recycling, imageAlt: "Older car at an organized recycling facility" },
  { title: "Exchange car", subtitle: "Move up to your next", icon: Tag, image: generatedImages.exchange, imageAlt: "Car key exchange beside two vehicles" },
];

const newCars = [
  "Curvv",
  "Sierra",
  "Defender",
  "Harrier",
  "Range Rover",
  "XEV 9S",
];

function SectionHeading({
  id,
  title,
  subtitle,
}: {
  id?: string;
  title: string;
  subtitle?: string;
}) {
  return (
    <div className="mb-5 flex flex-wrap items-end justify-between gap-3">
      <div>
        <h2
          id={id}
          className="text-2xl font-bold tracking-tight text-foreground sm:text-3xl"
        >
          {title}
        </h2>
        {subtitle && (
          <p className="mt-1 text-sm text-muted-foreground">{subtitle}</p>
        )}
      </div>
    </div>
  );
}

function TileCard({ item, imageLabel }: { item: Tile; imageLabel: string }) {
  return (
    <Card className="h-full min-w-0 overflow-hidden rounded-2xl py-0 shadow-none transition-shadow hover:shadow-md">
      <CardContent className="flex h-full flex-col p-3 sm:p-4">
        <div className="mb-2 flex min-h-12 items-start justify-between gap-2">
          <div>
            <h3 className="text-sm font-semibold leading-tight sm:text-base">
              {item.title}
            </h3>
            {item.subtitle && (
              <p className="mt-1 text-xs text-muted-foreground">
                {item.subtitle}
              </p>
            )}
          </div>
          {item.badge && <Badge className="shrink-0">{item.badge}</Badge>}
        </div>
        <ImagePlaceholder
          label={imageLabel}
          icon={item.icon}
          src={item.image}
          alt={item.imageAlt}
          fit={item.fit ?? (imageLabel === "Car photo" ? "contain" : "cover")}
          className="aspect-video h-auto min-h-0 w-full"
        />
      </CardContent>
    </Card>
  );
}

function TileGrid({
  items,
  imageLabel,
}: {
  items: Tile[];
  imageLabel: string;
}) {
  return (
    <div className="grid grid-cols-2 gap-3 md:grid-cols-4 md:gap-4">
      {items.map((item) => (
        <TileCard key={item.title} item={item} imageLabel={imageLabel} />
      ))}
    </div>
  );
}

export function MarketplaceSections() {
  const carsRef = useRef<HTMLDivElement>(null);

  const scrollCars = (direction: number) =>
    carsRef.current?.scrollBy({ left: direction * 340, behavior: "smooth" });

  return (
    <div className="mx-auto w-full min-w-0 max-w-7xl space-y-16 px-4 pb-20 pt-16 sm:px-6 sm:pt-20 lg:space-y-20 lg:px-8">
      <section aria-labelledby="buy-cars" className="scroll-mt-28">
        <SectionHeading
          id="buy-cars"
          title="Find a car you will love"
          subtitle="Browse cars for every kind of journey."
        />
        <TileGrid items={carCategories} imageLabel="Car photo" />
      </section>

      <section aria-labelledby="sell-car" className="scroll-mt-28">
        <SectionHeading
          id="sell-car"
          title="Sell your car, your way"
          subtitle="Simple services for your next move."
        />
        <TileGrid items={sellServices} imageLabel="Service photo" />
      </section>

      <section aria-labelledby="new-cars" className="scroll-mt-28">
        <div className="flex items-end justify-between gap-4">
          <SectionHeading
            id="new-cars"
            title="Trending new cars"
            subtitle="A look at the models making waves."
          />
          <div className="mb-5 hidden gap-2 sm:flex">
            <Button
              variant="outline"
              size="icon"
              aria-label="Scroll cars left"
              onClick={() => scrollCars(-1)}
            >
              <ChevronLeft />
            </Button>
            <Button
              variant="outline"
              size="icon"
              aria-label="Scroll cars right"
              onClick={() => scrollCars(1)}
            >
              <ChevronRight />
            </Button>
          </div>
        </div>
        <div
          ref={carsRef}
          className="flex snap-x snap-mandatory gap-3 overflow-x-auto pb-3 [scrollbar-width:none] [&::-webkit-scrollbar]:hidden"
        >
          {newCars.map((name, index) => (
            <Card
              key={name}
              className="w-44 shrink-0 snap-start overflow-hidden rounded-2xl py-0 shadow-none sm:w-52"
            >
              <CardContent className="p-3">
                <div className="mb-2 flex items-center justify-between">
                  <h3 className="font-semibold">{name}</h3>
                  <span className="text-2xl font-black text-muted-foreground/25">
                    {String(index + 1).padStart(2, "0")}
                  </span>
                </div>
                <ImagePlaceholder label={`${name} car`} src={trendingCarImage(name)} alt={`Representative ${name} vehicle`} fit="contain" className="aspect-video h-auto min-h-0" />
              </CardContent>
            </Card>
          ))}
        </div>
      </section>
    </div>
  );
}
