import type { Env, WarmQueueMessage } from "../types";
import { areTablesReadyInR2, forwardToContainer } from "../utils/cache";

/**
 * Queue consumer for background cache warming & dedicated full table unpacking:
 * - `video_warm`: Materializes seekable WebM with Cues in R2 shared track.
 * - `table_unpack`: Triggers full DataTable unpack + verification + `_ready.json` flag in the singleton Container.
 */
export async function handleWarmQueue(
  batch: MessageBatch<WarmQueueMessage>,
  env: Env
): Promise<void> {
  for (const msg of batch.messages) {
    try {
      if (msg.body.type === "video_warm") {
        const headers = new Headers({ "Content-Type": "application/json" });
        if (env.INTERNAL_API_TOKEN) {
          headers.set("X-Internal-Token", env.INTERNAL_API_TOKEN);
        }

        const resp = await forwardToContainer(
          env,
          new Request("http://container/internal/warm-video", {
            method: "POST",
            headers,
            body: JSON.stringify({ file: msg.body.file }),
          }),
          `video:${msg.body.file}`
        );

        if (!resp.ok) {
          const errText = await resp.text();
          throw new Error(`warm-video failed (${resp.status}): ${errText}`);
        }
      } else if (msg.body.type === "table_unpack") {
        if (msg.body.version && (await areTablesReadyInR2(env, msg.body.version))) {
          msg.ack();
          continue;
        }

        const headers = new Headers();
        if (env.INTERNAL_API_TOKEN) {
          headers.set("X-Internal-Token", env.INTERNAL_API_TOKEN);
        }

        const resp = await forwardToContainer(
          env,
          new Request("http://container/internal/unpack-tables", {
            method: "POST",
            headers,
          }),
          "table-unpack"
        );

        if (!resp.ok) {
          const errText = await resp.text();
          throw new Error(`unpack-tables failed (${resp.status}): ${errText}`);
        }
      }

      msg.ack();
    } catch (err) {
      console.error("Warm queue message failed:", msg.body, err);
      msg.retry();
    }
  }
}
