import type { Metadata } from "next"
import { SellCarExperience } from "@/components/marketplace/sell-car-experience"

export const metadata: Metadata = {
  title: "Sell Your Car | Cars24",
  description: "Start selling your car with the Cars24 UI preview.",
}

export default function SellCarPage() {
  return <SellCarExperience />
}
