# TianShiTools.Database.Cloudflare.Worker

Cloudflare Workers edge gateway & orchestration layer for [`TianShiTools.Database.Cloudflare.Api`](../TianShiTools.Database.Cloudflare.Api).

## Architecture Highlights
- **Edge Fast Path (`caches.default` + R2 + KV)**: 95%+ read requests are served directly from Cloudflare Edge Cache and R2 with `$0` egress and zero container wakeups.
- **Dual-Track R2 Cache**:
  - `endfield/shared/*`: Cross-version immutable media (Bundle WebP images, Audio MP3s, Video WebMs). Zero KV lookup, 30-day `immutable` edge caching.
  - `endfield/v/{version}/*`: Version-scoped DataTables, I18n shards, VFS/Bundle/Audio sharded indexes. Configure an R2 Lifecycle Rule on prefix `endfield/v/` (e.g. expire after 45 days).
- **Scale-to-Zero `basic` Container (1 GiB RAM / 4 GB Disk)**: Cold misses route through `UnpackContainer` Durable Object (single-flight coalescing + `sleepAfter: "5m"`).
- **Automated Version Sync**: Hourly Cron (`0 * * * *`) triggers `VersionSyncWorkflow` -> container `POST /internal/preload` -> atomic KV `active_version` flip.

## Quick Setup

1. Create Cloudflare resources:
   ```bash
   wrangler r2 bucket create tianshi-endfield-cache
   wrangler kv namespace create META_KV
   wrangler queues create tianshi-warm-queue
   ```
2. Update `kv_namespaces[0].id` in `wrangler.jsonc` with your KV namespace ID.
3. Configure R2 Lifecycle Rule in Cloudflare Dashboard for bucket `tianshi-endfield-cache`:
   - Prefix: `endfield/v/` -> Expire objects after `45` days (leaves `endfield/shared/` permanent).
4. Set required secrets for the Container's R2 S3 write credentials:
   ```bash
   wrangler secret put R2_SERVICE_URL      # https://<ACCOUNT_ID>.r2.cloudflarestorage.com
   wrangler secret put R2_BUCKET_NAME      # tianshi-endfield-cache
   wrangler secret put R2_ACCESS_KEY
   wrangler secret put R2_SECRET_KEY
   wrangler secret put INTERNAL_API_TOKEN  # random token protecting /internal/*
   ```
5. Deploy:
   ```bash
   npm install
   npm run typecheck
   npm run deploy
   ```
6. Bind a **Custom Domain** to the Worker in Cloudflare Dashboard so `caches.default` (Edge Cache API) is active.
