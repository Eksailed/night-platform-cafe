import { CHUNK_MANIFEST } from "./chunk-manifest";

interface Env {
  ASSETS: Fetcher;
}

export default {
  async fetch(request: Request, env: Env, ctx: ExecutionContext): Promise<Response> {
    const url = new URL(request.url);
    const entry = CHUNK_MANIFEST[url.pathname];

    if (!entry) {
      return env.ASSETS.fetch(request);
    }

    if (request.method !== "GET" && request.method !== "HEAD") {
      return new Response("Method Not Allowed", { status: 405 });
    }

    const headers = new Headers({
      "Content-Type": entry.contentType,
      "Content-Length": String(entry.totalSize),
      "Cache-Control": "public, max-age=31536000, immutable",
      "X-Content-Type-Options": "nosniff",
    });

    if (request.method === "HEAD") {
      return new Response(null, { status: 200, headers });
    }

    console.log(
      JSON.stringify({
        event: "chunked_asset_stream",
        path: url.pathname,
        parts: entry.parts.length,
        totalSize: entry.totalSize,
      })
    );

    const { readable, writable } = new FixedLengthStream(entry.totalSize);

    ctx.waitUntil(
      (async () => {
        try {
          for (let i = 0; i < entry.parts.length; i++) {
            const partUrl = new URL(entry.parts[i], url.origin);
            const partRes = await env.ASSETS.fetch(new Request(partUrl.toString(), { method: "GET" }));
            if (!partRes.ok || !partRes.body) {
              throw new Error(`Missing chunk part ${entry.parts[i]}: HTTP ${partRes.status}`);
            }
            const isLast = i === entry.parts.length - 1;
            await partRes.body.pipeTo(writable, { preventClose: !isLast });
          }
        } catch (err) {
          console.error(
            JSON.stringify({
              event: "chunked_asset_stream_error",
              path: url.pathname,
              error: err instanceof Error ? err.message : String(err),
            })
          );
          try {
            await writable.abort(err);
          } catch {
            // already closed/aborted
          }
        }
      })()
    );

    return new Response(readable, { status: 200, headers });
  },
};
