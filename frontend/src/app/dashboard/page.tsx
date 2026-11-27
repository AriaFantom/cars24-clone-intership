import type { Metadata } from "next";
import { DashboardExperience } from "@/components/marketplace/dashboard-experience";

export const metadata: Metadata = {
  title: "Your Dashboard | Cars24",
  description: "Manage your listings, bookings, and appointments.",
};

export default function DashboardPage() {
  return <DashboardExperience />;
}
