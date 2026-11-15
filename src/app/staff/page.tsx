import type { Metadata } from "next";
import { StaffRewardsDashboard } from "@/components/marketplace/staff-rewards-dashboard";

export const metadata: Metadata = { title: "Rewards Review | Cars24", description: "Staff-only deal and voucher review." };
export default function StaffPage() { return <StaffRewardsDashboard />; }
