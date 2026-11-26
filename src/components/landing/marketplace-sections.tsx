"use client";

import {
  CarFront,
  HeartHandshake,
  IndianRupee,
  ShieldCheck,
  type LucideIcon,
} from "lucide-react";
import { Card, CardContent } from "@/components/ui/card";
import { ImagePlaceholder } from "./image-placeholder";
import { generatedImages } from "@/lib/car-images";

type Tile = {
  title: string;
  icon?: LucideIcon;
  image: string;
  imageAlt: string;
  fit?: "cover" | "contain";
};

const carCategories: Tile[] = [
  { title: "All used cars", icon: CarFront, image: generatedImages.valuation, imageAlt: "Used car undergoing an inspection", fit: "cover" },
  {
    title: "Budget used cars",
    icon: IndianRupee,
    image: generatedImages.hatchback,
    imageAlt: "White compact budget hatchback",
  },
  {
    title: "Premium used cars",
    icon: ShieldCheck,
    image: generatedImages.sedan,
    imageAlt: "Midnight-blue premium sedan",
  },
];

const sellServices: Tile[] = [
  {
    title: "Sell your car",
    icon: HeartHandshake,
    image: generatedImages.handover,
    imageAlt: "Car key handover at a professional inspection bay",
  },
];

function SectionHeading({
  id,
  title,
}: {
  id?: string;
  title: string;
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
      </div>
    </div>
  );
}

function TileCard({ item, imageLabel }: { item: Tile; imageLabel: string }) {
  return (
    <Card className="h-full min-w-0">
      <CardContent className="h-full">
        <h3 className="font-semibold">{item.title}</h3>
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
    <div className={items.length === 1
      ? "grid max-w-md grid-cols-1 gap-3 md:gap-4"
      : "grid grid-cols-1 gap-3 sm:grid-cols-2 md:gap-4 lg:grid-cols-3"}>
      {items.map((item) => (
        <TileCard key={item.title} item={item} imageLabel={imageLabel} />
      ))}
    </div>
  );
}

export function MarketplaceSections() {
  return (
    <div className="mx-auto w-full min-w-0 max-w-7xl space-y-16 px-4 pb-20 pt-16 sm:px-6 sm:pt-20 lg:space-y-20 lg:px-8">
      <section aria-labelledby="buy-cars" className="scroll-mt-28">
        <SectionHeading
          id="buy-cars"
          title="Used cars"
        />
        <TileGrid items={carCategories} imageLabel="Car photo" />
      </section>

      <section aria-labelledby="sell-car" className="scroll-mt-28">
        <SectionHeading
          id="sell-car"
          title="Sell your car"
        />
        <TileGrid items={sellServices} imageLabel="Service photo" />
      </section>
    </div>
  );
}
