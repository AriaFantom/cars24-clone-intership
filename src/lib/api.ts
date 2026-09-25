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
  if (options.body) headers.set("Content-Type", "application/json");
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
  location: string;
  category: string;
  maintenance?: MaintenanceSummary | null;
  specs: {
    year: number;
    km: number;
    fuel: string;
    transmission: string;
    owner: string;
  };
};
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
};
export type Appointment = {
  id: string;
  scheduledAtUtc: string;
  location: string;
  status: string;
};
export const errorMessage = (error: unknown) =>
  error instanceof Error
    ? error.message
    : "Something went wrong. Please try again.";
