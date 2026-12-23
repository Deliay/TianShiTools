import { WorkflowEntrypoint, WorkflowEvent, WorkflowStep } from "cloudflare:workers";
import type { Env, VersionSyncParams } from "../types";
import { ACTIVE_VERSION_KV_KEY, buildVersionedKey, forwardToContainer } from "../utils/cache";
import { D1_INDEXED_VERSION_KV_KEY } from "../routes/search";

interface PreloadSummary {
  version: string;
  tablesPreloaded: boolean;
  bundleIndexesBuilt: boolean;
  audioShardsBuilt: boolean;
  mapBgmPreloaded: boolean;
  elapsedMilliseconds: number;
}

interface SearchIndexManifest {
  version: string;
  i18nFiles: Array<{ locale: string; key: string }>;
  refFiles: string[];
}

const ROWS_PER_INSERT = 20; // 20 * 4 params = 80 params (< D1 100-param limit)
const STMTS_PER_BATCH = 50; // 1,000 rows per D1 batch() call

async function flushD1Batch(db: D1Database, stmts: D1PreparedStatement[]): Promise<void> {
  if (stmts.length === 0) return;
  await db.batch(stmts);
  stmts.length = 0;
}

/**
 * Durable multi-step version update pipeline triggered by hourly Cron (`0 * * * *`):
 * 1. Calls Container `POST /internal/preload` to unpack tables via /tmp, upload sharded indexes,
 *    and export chunked NDJSON search indexes to R2.
 * 2. Ingests NDJSON search chunks from R2 into Cloudflare D1 (SQLite FTS5 trigram) in durable steps.
 * 3. Atomically flips `active_version` & `d1_indexed_version` in KV and purges old D1 rows.
 */
export class VersionSyncWorkflow extends WorkflowEntrypoint<Env, VersionSyncParams> {
  override async run(event: WorkflowEvent<VersionSyncParams>, step: WorkflowStep): Promise<PreloadSummary> {
    const currentKvVersion = await step.do("read-current-version", async () => {
      return (await this.env.META_KV.get(ACTIVE_VERSION_KV_KEY)) ?? "";
    });

    const summary = await step.do(
      "preload-latest-version",
      {
        retries: { limit: 3, delay: "30 seconds", backoff: "exponential" },
        timeout: "10 minutes",
      },
      async () => {
        const headers = new Headers();
        if (this.env.INTERNAL_API_TOKEN) {
          headers.set("X-Internal-Token", this.env.INTERNAL_API_TOKEN);
        }

        const resp = await forwardToContainer(
          this.env,
          new Request("http://container/internal/preload", { method: "POST", headers }),
          "preload-singleton"
        );

        if (!resp.ok) {
          const text = await resp.text();
          throw new Error(`Container preload failed (${resp.status}): ${text}`);
        }

        return (await resp.json()) as PreloadSummary;
      }
    );

    const version = summary.version;
    const currentD1Version = await step.do("read-d1-version", async () => {
      return (await this.env.META_KV.get(D1_INDEXED_VERSION_KV_KEY)) ?? "";
    });

    if (version && (event.payload?.force || currentD1Version !== version)) {
      const manifest = await step.do("load-search-manifest", async () => {
        const manifestKey = buildVersionedKey(this.env.R2_KEY_PREFIX, version, "search-index", "manifest.json");
        const obj = await this.env.R2_BUCKET.get(manifestKey);
        if (!obj) return null;
        return (await obj.json()) as SearchIndexManifest;
      });

      if (manifest) {
        await step.do("reset-d1-target-version", async () => {
          await this.env.SEARCH_DB.batch([
            this.env.SEARCH_DB.prepare("DELETE FROM i18n_texts WHERE version = ?1").bind(version),
            this.env.SEARCH_DB.prepare("DELETE FROM i18n_fts WHERE version = ?1").bind(version),
            this.env.SEARCH_DB.prepare("DELETE FROM table_refs WHERE version = ?1").bind(version),
          ]);
        });

        for (let i = 0; i < manifest.i18nFiles.length; i++) {
          const file = manifest.i18nFiles[i];
          await step.do(
            `ingest-d1-i18n-${i}`,
            { retries: { limit: 3, delay: "10 seconds", backoff: "exponential" } },
            async () => {
              const obj = await this.env.R2_BUCKET.get(file.key);
              if (!obj) return 0;
              const text = await obj.text();
              const lines = text.split("\n");
              const stmts: D1PreparedStatement[] = [];
              let rows: Array<[number, string]> = [];
              let total = 0;

              const pushRows = async () => {
                if (rows.length === 0) return;
                const placeholders = rows.map(() => "(?, ?, ?, ?)").join(",");
                const textParams: unknown[] = [];
                const ftsParams: unknown[] = [];
                for (const [id, val] of rows) {
                  textParams.push(version, file.locale, id, val);
                  ftsParams.push(val, version, file.locale, id);
                }
                stmts.push(
                  this.env.SEARCH_DB.prepare(
                    `INSERT OR IGNORE INTO i18n_texts (version, locale, id, text) VALUES ${placeholders}`
                  ).bind(...textParams),
                  this.env.SEARCH_DB.prepare(
                    `INSERT INTO i18n_fts (text, version, locale, id) VALUES ${placeholders}`
                  ).bind(...ftsParams)
                );
                total += rows.length;
                rows = [];
                if (stmts.length >= STMTS_PER_BATCH) {
                  await flushD1Batch(this.env.SEARCH_DB, stmts);
                }
              };

              for (const line of lines) {
                if (!line) continue;
                const [id, val] = JSON.parse(line) as [number, string];
                rows.push([id, val]);
                if (rows.length >= ROWS_PER_INSERT) {
                  await pushRows();
                }
              }
              await pushRows();
              await flushD1Batch(this.env.SEARCH_DB, stmts);
              return total;
            }
          );
        }

        for (let i = 0; i < manifest.refFiles.length; i++) {
          const key = manifest.refFiles[i];
          await step.do(
            `ingest-d1-refs-${i}`,
            { retries: { limit: 3, delay: "10 seconds", backoff: "exponential" } },
            async () => {
              const obj = await this.env.R2_BUCKET.get(key);
              if (!obj) return 0;
              const text = await obj.text();
              const lines = text.split("\n");
              const stmts: D1PreparedStatement[] = [];
              let rows: Array<[number, string, string]> = [];
              let total = 0;

              const pushRows = async () => {
                if (rows.length === 0) return;
                const placeholders = rows.map(() => "(?, ?, ?, ?)").join(",");
                const params: unknown[] = [];
                for (const [id, tableName, jsonPath] of rows) {
                  params.push(version, id, tableName, jsonPath);
                }
                stmts.push(
                  this.env.SEARCH_DB.prepare(
                    `INSERT INTO table_refs (version, id, table_name, json_path) VALUES ${placeholders}`
                  ).bind(...params)
                );
                total += rows.length;
                rows = [];
                if (stmts.length >= STMTS_PER_BATCH) {
                  await flushD1Batch(this.env.SEARCH_DB, stmts);
                }
              };

              for (const line of lines) {
                if (!line) continue;
                const [id, tableName, jsonPath] = JSON.parse(line) as [number, string, string];
                rows.push([id, tableName, jsonPath]);
                if (rows.length >= ROWS_PER_INSERT) {
                  await pushRows();
                }
              }
              await pushRows();
              await flushD1Batch(this.env.SEARCH_DB, stmts);
              return total;
            }
          );
        }

        await step.do("mark-d1-ready-and-cleanup-old", async () => {
          await this.env.META_KV.put(D1_INDEXED_VERSION_KV_KEY, version);
          await this.env.SEARCH_DB.batch([
            this.env.SEARCH_DB.prepare("DELETE FROM i18n_texts WHERE version != ?1").bind(version),
            this.env.SEARCH_DB.prepare("DELETE FROM i18n_fts WHERE version != ?1").bind(version),
            this.env.SEARCH_DB.prepare("DELETE FROM table_refs WHERE version != ?1").bind(version),
          ]);
        });
      }
    }

    if (version && (event.payload?.force || version !== currentKvVersion)) {
      await step.do("atomic-switch-kv-version", async () => {
        await this.env.META_KV.put(ACTIVE_VERSION_KV_KEY, version);
      });
    }

    return summary;
  }
}
