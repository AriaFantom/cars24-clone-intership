import type { Car } from "@/lib/api";

export const generatedImages = {
  hero: "/images/ai/marketplace-hero.png",
  hatchback: "/images/ai/compact-hatchback.png",
  sedan: "/images/ai/premium-sedan.png",
  suv: "/images/ai/compact-suv.png",
  handover: "/images/ai/car-handover.png",
  valuation: "/images/ai/car-valuation.png",
} as const;

export function carFallbackImage(car: Pick<Car, "model" | "bodyType">) {
  const text = `${car.model} ${car.bodyType ?? ""}`.toLowerCase();
  if (/sedan|city|verna|ciaz|amaze/.test(text)) return generatedImages.sedan;
  if (/suv|thar|nexon|harrier|defender|sierra|xev/.test(text)) return generatedImages.suv;
  return generatedImages.hatchback;
}
