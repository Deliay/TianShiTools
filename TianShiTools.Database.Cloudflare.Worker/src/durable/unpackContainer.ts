import { Container } from "@cloudflare/containers";
import type { Env } from "../types";

/**
 * Durable Object wrapping the .NET 10 `TianShiTools.Database.Cloudflare.Api` container (`basic`: 1 GiB RAM / 4 GB Disk).
 * - Automatically sleeps after 5 minutes of inactivity (Scale-to-Zero).
 * - Coalesces concurrent cold-miss GET requests for the same path (Single-Flight) so duplicate misses
 *   don't trigger redundant CDN unpacking or transcoding.
 */
interface CoalescedResponse {
  status: number;
  headers: Array<[string, string]>;
  body: ArrayBuffer;
}

export class UnpackContainer extends Container<Env> {
  defaultPort = 8080;
  sleepAfter = "5m";

  private static readonly MAX_CONCURRENT = 4;

  private inFlight = new Map<string, Promise<CoalescedResponse>>();
  private activeCount = 0;
  private waitQueue: Array<() => void> = [];

  constructor(ctx: DurableObjectState<Env>, env: Env) {
    super(ctx, env);
    const vars: Record<string, string> = {
      ASPNETCORE_HTTP_PORTS: "8080",
      R2Storage__Enabled: env.R2_BUCKET_NAME ? "true" : "false",
      R2Storage__KeyPrefix: env.R2_KEY_PREFIX || "endfield",
      R2Storage__Region: "auto",
      R2Storage__ForcePathStyle: "true",
      R2Storage__EnableChkRangeCache: "false",
      R2Storage__I18nShardCount: env.I18N_SHARD_COUNT || "256",
      CloudflareApi__BootstrapOnStartup: "false",
    };

    if (env.R2_SERVICE_URL) vars.R2Storage__ServiceUrl = env.R2_SERVICE_URL;
    if (env.R2_BUCKET_NAME) vars.R2Storage__BucketName = env.R2_BUCKET_NAME;
    if (env.R2_ACCESS_KEY) vars.R2Storage__AccessKey = env.R2_ACCESS_KEY;
    if (env.R2_SECRET_KEY) vars.R2Storage__SecretKey = env.R2_SECRET_KEY;
    if (env.INTERNAL_API_TOKEN) vars.CloudflareApi__InternalApiToken = env.INTERNAL_API_TOKEN;

    this.envVars = vars;
  }

  private acquireSlot(): Promise<void> {
    if (this.activeCount < UnpackContainer.MAX_CONCURRENT) {
      this.activeCount++;
      return Promise.resolve();
    }
    return new Promise<void>((resolve) => {
      this.waitQueue.push(resolve);
    });
  }

  private releaseSlot(): void {
    const next = this.waitQueue.shift();
    if (next) {
      next();
    } else {
      this.activeCount = Math.max(0, this.activeCount - 1);
    }
  }

  private async fetchWithSlot(request: Request): Promise<Response> {
    await this.acquireSlot();
    try {
      return await super.fetch(request);
    } finally {
      this.releaseSlot();
    }
  }

  private async fetchCoalesced(request: Request): Promise<CoalescedResponse> {
    const resp = await this.fetchWithSlot(request);
    const body = await resp.arrayBuffer();
    const headers: Array<[string, string]> = [];
    resp.headers.forEach((v, k) => headers.push([k, v]));
    return { status: resp.status, headers, body };
  }

  override async fetch(request: Request): Promise<Response> {
    const url = new URL(request.url);
    const isInternal = url.pathname.startsWith("/internal/");
    const isCoalesceable =
      request.method === "GET" &&
      !request.headers.has("Range") &&
      !url.pathname.startsWith("/vfs/Video/file/");

    if (isInternal) {
      return super.fetch(request);
    }

    if (!isCoalesceable) {
      return this.fetchWithSlot(request);
    }

    const key = `${url.pathname}${url.search}`;
    let promise = this.inFlight.get(key);
    const isOwner = !promise;
    if (!promise) {
      promise = this.fetchCoalesced(request);
      this.inFlight.set(key, promise);
    }

    try {
      const result = await promise;
      return new Response(result.body.slice(0), {
        status: result.status,
        headers: result.headers,
      });
    } finally {
      if (isOwner) {
        this.inFlight.delete(key);
      }
    }
  }
}
