const configuredUrl = process.env.NEXT_PUBLIC_API_URL;
const baseUrl = (
  configuredUrl ||
  (process.env.NODE_ENV === "development" ? "http://localhost:5035" : "")
).replace(/\/$/, "");

export class ApiError extends Error {
  constructor(
    message: string,
    public status: number,
  ) {
    super(message);
  }
}

export async function api<T>(
  path: string,
  options: RequestInit = {},
): Promise<T> {
  if (!baseUrl)
    throw new ApiError("The API address has not been configured.", 0);
  const headers = new Headers(options.headers);
  if (options.body && !(options.body instanceof FormData))
    headers.set("Content-Type", "application/json");
  if (
    options.method &&
    !["GET", "HEAD"].includes(options.method.toUpperCase())
  ) {
    const { token } = await api<{ token: string }>("/api/auth/csrf");
    headers.set("X-CSRF-TOKEN", token);
  }
  let response: Response;
  try {
    response = await fetch(`${baseUrl}${path}`, {
      ...options,
      headers,
      credentials: "include",
      cache: "no-store",
      signal: options.signal ?? AbortSignal.timeout(15000),
    });
  } catch {
    throw new ApiError(
      "Cannot reach the server. Check your connection and try again.",
      0,
    );
  }
  if (!response.ok) {
    const body = await response.json().catch(() => null);
    const validation = body?.errors
      ? Object.values(body.errors).flat().join(" ")
      : null;
    const message =
      response.status === 401
        ? "Please sign in to continue."
        : response.status === 429
          ? "Too many requests. Please wait a minute and try again."
          : response.status >= 500
            ? "The service is temporarily unavailable. Please try again."
            : body?.message ||
              validation ||
              body?.detail ||
              "The request could not be completed. Please check your details.";
    throw new ApiError(message, response.status);
  }
  return response.status === 204 ? (undefined as T) : response.json();
}

export type User = {
  id: string;
  fullName: string;
  email: string;
  phone: string;
};
export type Car = {
  id: string;
  title: string;
  brand: string;
  model: string;
  variant: string;
  price: number;
  bodyType?: string;
  isOffRoad?: boolean | null;
  pricingSettings?: { enabled: boolean; minimumPrice: number | null; maximumPrice: number | null };
  pricing?: RegionalPrice | null;
  version?: number;
  publishedAtUtc?: string | null;
  location: string;
  cityId?: string | null;
  category: string;
  images?: string[];
  maintenance?: MaintenanceSummary | null;
  specs: {
    year: number;
    km: number;
    fuel: string;
    transmission: string;
    owner: string;
  };
};
export type CarSearchItem = {
  car: Car;
  score: number;
  matchTier: string;
  mismatches: string[];
};
export type CarSearchFacets = {
  brands: string[];
  models: string[];
  fuels: string[];
  transmissions: string[];
  bodyTypes: string[];
  owners: string[];
  locations: string[];
  categories: string[];
};
export type CarSearchResponse = {
  results: CarSearchItem[];
  similarCars: CarSearchItem[];
  exactMatchTotal: number;
  page: number;
  pageSize: number;
  totalPages: number;
  sort: string;
  filters: CarSearchFacets;
  snapshotAtUtc: string;
  rankingVersion: string;
};
export type CarSuggestion = { text: string; type: string; highlight: string };
export type CarSuggestionsResponse = { suggestions: CarSuggestion[]; snapshotAtUtc: string };
export type City = {
  id: string;
  name: string;
  state: string;
  pricingRegionId: string;
  center: { latitude: number; longitude: number };
  aliases: string[];
};
export type CityCatalog = { version: string; cities: City[] };
export type CityResolution = { status: string; city: City | null; confirmationRequired: boolean; message: string };
export type Facility = {
  distanceFromCityCenterKm?: number | null;
  id: string;
  cityId: string;
  name: string;
  category: "platform-hub" | "pickup-point" | "service-centre";
  address: string;
  latitude: number;
  longitude: number;
  platformVerified: boolean;
  sourceName: string;
  sourceUrl: string;
  importedAtUtc: string;
  potentiallyOutdated: boolean;
};
export type RegionalPrice = {
  status: string;
  basePrice: number;
  recommendedPrice: number;
  effectivePrice: number;
  automationEnabled: boolean;
  constrainedBySellerLimits: boolean;
  sellerMinimumPrice: number | null;
  sellerMaximumPrice: number | null;
  bodyType: string;
  isOffRoad: boolean;
  regionId: string | null;
  regionName: string;
  regionSource: string;
  regionConfirmationRequired: boolean;
  multiplier: number;
  adjustments: { code: string; label: string; percent: number }[];
  fuel: { petrolPrice: number | null; dieselPrice: number | null; sourceUpdatedAtUtc: string | null; locationName?: string; locationType?: "city" | "state"; stale: boolean; sourceName: string; sourceUrl: string } | null;
  calculatedAtUtc: string;
  rulesVersion: string;
  methodology: string;
};
export type PricingRegion = { id: string; name: string; isCity: boolean; parentRegionId: string; hillMarket: boolean };
export type PricingContext = {
  region: { id: string | null; name: string; source: string; confirmationRequired: boolean; hillMarket: boolean };
  attribution: string;
};
export type PricingQuote = { token: string; estimate: RegionalPrice; expiresAtUtc: string };
export type MaintenanceSummary = {
  status: "available" | "unavailable";
  level: string;
  monthlyEstimate: number | null;
  basis: string | null;
};
export type MaintenanceEstimate = {
  summary: MaintenanceSummary;
  monthlyLow: number | null;
  monthlyHigh: number | null;
  annualTotal: number | null;
  annualService: number | null;
  annualWearAndRepairReserve: number | null;
  ageYears: number;
  kilometres: number;
  ageMultiplier: number;
  mileageMultiplier: number;
  reasons: string[];
  insights: { text: string }[];
  sources: { title: string; url: string }[];
  researchedAt: string | null;
  catalogVersion: string;
  methodology: string;
};
export type Booking = {
  id: string;
  carId: string;
  preferredAtUtc: string;
  createdAtUtc: string;
  quotedAskingPrice?: number | null;
  pricingRegionId?: string | null;
};
export type Appointment = {
  id: string;
  carId: string;
  scheduledAtUtc: string;
  location: string;
  status: string;
};
export type Offer = {
  id: string;
  carId: string;
  buyerId: string;
  sellerId: string;
  amount: number;
  quotedAskingPrice?: number | null;
  pricingRegionId?: string | null;
  status: string;
  history: { amount: number; status: string; atUtc: string }[];
};
export type Conversation = {
  id: string;
  carId: string;
  buyerId: string;
  sellerId: string;
  blockedBy: string | null;
};
export type ChatMessage = {
  id: string;
  conversationId: string;
  senderId: string;
  recipientId: string;
  text: string;
  attachmentIds?: string[];
  createdAtUtc: string;
  readAtUtc: string | null;
};
export type NotificationItem = {
  id: string;
  category: string;
  title: string;
  url: string;
  createdAtUtc: string;
  readAtUtc: string | null;
};
export type NotificationPage = {
  items: NotificationItem[];
  nextCursor: string | null;
  unread: number;
};
export type NotificationPreferences = {
  inApp: Record<string, boolean>;
  push: Record<string, boolean>;
  pushPaused: boolean;
  quietHoursEnabled: boolean;
  quietStart: string;
  quietEnd: string;
  timeZone: string;
};
export type ReferralDetails = { code: string; link: string; referredByCode: string | null };
export type WalletLedgerEntry = { id: string; type: string; amount: number; reason: string; balanceAfter: number; createdAtUtc: string };
export type ServiceVoucher = { id: string; nameSnapshot: string; descriptionSnapshot: string; pointsCost: number; status: string; createdAtUtc: string };
export type WalletSummary = { transactionsAvailable: boolean; balance: number; spendableBalance: number; recoveryBalance: number; lifetimeEarned: number; entries: WalletLedgerEntry[]; vouchers: ServiceVoucher[]; nextCursor: string | null };
export type DealCompletion = { id: string; carId: string; buyerId: string; sellerId: string; sourceType: string; sourceId: string; status: string; buyerConfirmedAtUtc: string | null; sellerConfirmedAtUtc: string | null; createdAtUtc: string; reviewNote?: string | null };
export type EligibleDealSource = { sourceType: string; sourceId: string; carId: string; carTitle: string; role: string; description: string };
export type ServiceCatalogItem = { id: string; name: string; description: string; pointCost: number; fulfillmentInstructions: string; enabled: boolean };
export type ServiceCatalog = { version: string; services: ServiceCatalogItem[]; redemptionEnabled: boolean };
export type StaffCapabilities = { isStaff: boolean; rewardsTransactionsAvailable: boolean };
export const apiBaseUrl = baseUrl;
export const errorMessage = (error: unknown) =>
  error instanceof Error
    ? error.message
    : "Something went wrong. Please try again.";
