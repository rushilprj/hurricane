import staticRoutes from "./static-routes.json" with { type: "json" };

const GSC_META_PLACEHOLDER = "HURRICANE_GSC_TOKEN_PLACEHOLDER";

export default {
  async fetch(request, env, ctx) {
    const url = new URL(request.url);
    const pathname = url.pathname;

    // 1. Google Search Console HTML File Verification
    //    e.g. env.GOOGLE_VERIFICATION_FILE = "google1234567890abcdef.html"
    if (env.GOOGLE_VERIFICATION_FILE) {
      const filename = String(env.GOOGLE_VERIFICATION_FILE).trim().replace(/^\/+/, "");
      const expectedPath = `/${filename}`;
      if (/^\/google[a-zA-Z0-9]+\.html$/.test(expectedPath) && pathname === expectedPath) {
        return new Response(`google-site-verification: ${filename}`, {
          status: 200,
          headers: {
            "content-type": "text/html; charset=utf-8",
            "cache-control": "no-store"
          }
        });
      }
    }

    // 2. Static SEO / AEO / AIO / PWA / OG routes
    const route = staticRoutes[pathname];
    if (route && (request.method === "GET" || request.method === "HEAD")) {
      const headers = {
        "content-type": route.contentType,
        "cache-control": route.cacheControl || "public, max-age=3600"
      };
      return new Response(request.method === "HEAD" ? null : route.body, {
        status: 200,
        headers
      });
    }

    // 3. Serve Static Assets (WebGL / WebPreview) with optional GSC meta token injection
    if (env.ASSETS) {
      const assetResponse = await env.ASSETS.fetch(request);
      const contentType = assetResponse.headers.get("content-type") || "";

      if (contentType.includes("text/html")) {
        let html = await assetResponse.text();
        if (env.GOOGLE_SITE_VERIFICATION && html.includes(GSC_META_PLACEHOLDER)) {
          const token = String(env.GOOGLE_SITE_VERIFICATION).trim();
          html = html.replaceAll(GSC_META_PLACEHOLDER, token);
        }

        const headers = new Headers(assetResponse.headers);
        headers.set("content-type", "text/html; charset=utf-8");
        headers.delete("content-length");
        headers.delete("content-encoding");
        return new Response(request.method === "HEAD" ? null : html, {
          status: assetResponse.status,
          statusText: assetResponse.statusText,
          headers
        });
      }

      return assetResponse;
    }

    // 4. Fallback: serve WebPreview/index.html & WebPreview/js/*.js when env.ASSETS is not yet bound
    if (pathname === "/" || pathname === "/index.html") {
      const upstream = await fetch(
        "https://raw.githubusercontent.com/rushilprj/hurricane/main/WebPreview/index.html",
        { cf: { cacheTtl: 60, cacheEverything: true } }
      );
      if (upstream.ok) {
        let html = await upstream.text();
        if (env.GOOGLE_SITE_VERIFICATION) {
          const token = String(env.GOOGLE_SITE_VERIFICATION).trim();
          html = html.includes(GSC_META_PLACEHOLDER)
            ? html.replaceAll(GSC_META_PLACEHOLDER, token)
            : html;
        }
        return new Response(request.method === "HEAD" ? null : html, {
          status: 200,
          headers: {
            "content-type": "text/html; charset=utf-8",
            "cache-control": "public, max-age=60"
          }
        });
      }
    }

    const ALLOWED_JS_MODULES = new Set([
      "/js/pbr-sky.js",
      "/js/world-terrain.js",
      "/js/character-vehicles.js",
      "/js/vfx-audio.js",
      "/js/gameplay-ui.js"
    ]);
    if (ALLOWED_JS_MODULES.has(pathname) && (request.method === "GET" || request.method === "HEAD")) {
      const upstream = await fetch(
        `https://raw.githubusercontent.com/rushilprj/hurricane/main/WebPreview${pathname}`,
        { cf: { cacheTtl: 60, cacheEverything: true } }
      );
      if (upstream.ok) {
        const js = request.method === "HEAD" ? null : await upstream.text();
        return new Response(js, {
          status: 200,
          headers: {
            "content-type": "application/javascript; charset=utf-8",
            "cache-control": "public, max-age=60"
          }
        });
      }
    }

    return new Response("Not Found", { status: 404 });
  }
};
