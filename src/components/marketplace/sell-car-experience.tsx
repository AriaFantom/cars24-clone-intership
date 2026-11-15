import Image from "next/image";
import Link from "next/link";
import { ArrowRight } from "lucide-react";
import { Button } from "@/components/ui/button";
import { generatedImages } from "@/lib/car-images";
import { ListingForm } from "./listing-form";
import { MarketplaceNav } from "./marketplace-nav";

export function SellCarExperience() {
  return (
    <>
      <MarketplaceNav active="/sell-car" />
      <main className="flex-1 bg-muted/45">
        <div className="mx-auto grid w-full max-w-7xl items-start gap-7 px-4 py-7 sm:px-6 sm:py-10 lg:grid-cols-[minmax(0,0.8fr)_minmax(0,1.2fr)] lg:gap-10 lg:px-8 xl:gap-14">
          <section aria-labelledby="sell-heading" className="flex min-w-0 flex-col gap-5 lg:gap-7">
            <div>
              <h1 id="sell-heading" className="text-3xl font-bold tracking-tight sm:text-4xl">Sell your car</h1>
              <p className="mt-2 max-w-sm text-base leading-relaxed text-muted-foreground">
                Add your car’s details and set an asking price so buyers in your city can find it.
              </p>
            </div>
            <div className="relative aspect-[2/1] overflow-hidden rounded-2xl bg-muted sm:aspect-[16/9] lg:aspect-[4/3]">
              <Image
                src={generatedImages.handover}
                alt="A seller handing over the keys beside a car"
                fill
                loading="eager"
                fetchPriority="high"
                sizes="(max-width: 639px) calc(100vw - 32px), (max-width: 1023px) calc(100vw - 48px), (max-width: 1280px) 37vw, 464px"
                className="object-cover object-[50%_30%] sm:object-center"
              />
            </div>
            <div className="hidden flex-wrap items-center gap-2 lg:flex">
              <p className="text-sm text-muted-foreground">Already have a listing?</p>
              <Button variant="link" asChild>
                <Link href="/dashboard?section=listings">Manage your listings <ArrowRight data-icon="inline-end" aria-hidden="true" /></Link>
              </Button>
            </div>
          </section>
          <ListingForm />
        </div>
      </main>
    </>
  );
}
