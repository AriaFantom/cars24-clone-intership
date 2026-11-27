import type { Metadata } from "next";
import { SearchableBuyCarExperience } from "@/components/marketplace/searchable-buy-car-experience";

export const metadata: Metadata = {
  title: "Buy Used Cars | Cars24",
  description: "Browse used cars and request a booking or test drive.",
};

export default function BuyCarPage() {
  return <SearchableBuyCarExperience />;
}
