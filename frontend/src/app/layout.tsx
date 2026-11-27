import type { Metadata } from "next";
import "@fontsource-variable/roboto";
import "./globals.css";

export const metadata: Metadata = {
  title: "Cars24 | Buy and Sell Cars",
  description: "Explore used cars, sell your car, and manage your car activity.",
};

export default function RootLayout({ children }: LayoutProps<"/">) {
  return (
    <html lang="en" className="h-full antialiased">
      <body className="min-h-full font-sans flex flex-col">{children}</body>
    </html>
  );
}
