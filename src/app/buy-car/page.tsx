import type { Metadata } from "next"
import { BuyCarExperience } from "@/components/marketplace/buy-car-experience"

export const metadata: Metadata = {
  title: "Buy Used Cars | Cars24",
  description: "Browse and filter used cars in the Cars24 UI preview.",
}

export default function BuyCarPage() {
  return <BuyCarExperience />
}
