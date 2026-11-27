import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  reactCompiler: true,
  poweredByHeader: false,
  async rewrites() {
    const origin = process.env.MARKETPLACE_API_ORIGIN;
    if (!origin) return [];

    const upstream = new URL(origin);
    if (upstream.protocol !== "https:" || upstream.origin !== origin) {
      throw new Error("MARKETPLACE_API_ORIGIN must be an exact HTTPS origin.");
    }

    return [{ source: "/backend/api/:path*", destination: origin + "/api/:path*" }];
  },
  async headers() {
    return [{ source: "/:path*", headers: [
      { key: "X-Content-Type-Options", value: "nosniff" },
      { key: "X-Frame-Options", value: "DENY" },
      { key: "Referrer-Policy", value: "strict-origin-when-cross-origin" },
      { key: "Permissions-Policy", value: "camera=(), microphone=(), geolocation=(self)" },
      { key: "Content-Security-Policy", value: "frame-ancestors 'none'; base-uri 'self'; object-src 'none'" },
    ] }]
  },
};

export default nextConfig;
