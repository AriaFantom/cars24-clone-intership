import type { Metadata } from "next"
import { DashboardExperience } from "@/components/marketplace/dashboard-experience"

export const metadata: Metadata = {
  title: "Your Dashboard | Cars24",
  description: "View listed, sold, and bought cars in one dashboard.",
}

export default function DashboardPage() {
  return <DashboardExperience />
}
