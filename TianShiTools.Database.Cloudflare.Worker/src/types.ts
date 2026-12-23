export type WarmQueueMessage =
  | { type: "video_warm"; file: string }
  | { type: "table_unpack"; version?: string };

export interface VersionSyncParams {
  force?: boolean;
}

export interface Env {
  R2_BUCKET: R2Bucket;
  META_KV: KVNamespace;
  SEARCH_DB: D1Database;
  WARM_QUEUE: Queue<WarmQueueMessage>;
  UNPACK_DO: DurableObjectNamespace;
  VERSION_WORKFLOW: Workflow<VersionSyncParams>;

  // Public vars
  R2_KEY_PREFIX: string;
  I18N_SHARD_COUNT: string;

  // Secrets (configured via `wrangler secret put`)
  R2_SERVICE_URL?: string;
  R2_BUCKET_NAME?: string;
  R2_ACCESS_KEY?: string;
  R2_SECRET_KEY?: string;
  INTERNAL_API_TOKEN?: string;
}
