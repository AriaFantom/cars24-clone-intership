import { HeroSection } from "@/components/landing/hero-section";
import { MarketplaceSections } from "@/components/landing/marketplace-sections";
import { SiteFooter } from "@/components/landing/site-footer";
import { SiteHeader } from "@/components/landing/site-header";

export default function Home() {
  return (
    <>
      <SiteHeader />
      <main>
        <HeroSection />
        <MarketplaceSections />
      </main>
      <SiteFooter />
    </>
  );
}
