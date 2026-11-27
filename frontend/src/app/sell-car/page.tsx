import type { Metadata } from "next";
import { SellCarExperience } from "@/components/marketplace/sell-car-experience";

export const metadata: Metadata = {
  title: "Sell Your Car | Cars24",
  description: "List your car and manage it from your Cars24 account.",
};

export default function SellCarPage() {
  return <SellCarExperience />;
}
