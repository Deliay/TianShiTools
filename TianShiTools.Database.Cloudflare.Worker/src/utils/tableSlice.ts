/**
 * Streaming UTF-8 byte-level JSON slicers for Cloudflare Workers (128 MiB RAM ceiling).
 * Extracts a single top-level property, top-level keys array, or brief summary array directly
 * from an R2 `ReadableStream<Uint8Array>` without parsing the full table JSON into V8 heap.
 */

const BYTE_SPACE = 0x20;
const BYTE_TAB = 0x09;
const BYTE_LF = 0x0a;
const BYTE_CR = 0x0d;
const BYTE_QUOTE = 0x22;
const BYTE_COMMA = 0x2c;
const BYTE_COLON = 0x3a;
const BYTE_BACKSLASH = 0x5c;
const BYTE_LBRACE = 0x7b;
const BYTE_RBRACE = 0x7d;
const BYTE_LBRACKET = 0x5b;
const BYTE_RBRACKET = 0x5d;

const textEncoder = new TextEncoder();
const textDecoder = new TextDecoder("utf-8");

export const BRIEF_ALLOWED_FIELDS: Readonly<Record<string, readonly string[]>> = {
  CharacterTable: [
    "charId",
    "name",
    "rarity",
    "charTypeId",
    "profession",
    "weaponType",
    "sortOrder",
    "mainAttrType",
    "subAttrType",
  ],
  WeaponBasicTable: ["weaponId", "rarity", "weaponType"],
  ItemTable: ["id", "iconId", "name", "rarity", "showingType", "type", "sortId1", "sortId2"],
};

function isWhitespace(b: number): boolean {
  return b === BYTE_SPACE || b === BYTE_TAB || b === BYTE_LF || b === BYTE_CR;
}

function concatUint8Arrays(chunks: Uint8Array[], trimTrailingWs = false): Uint8Array {
  let total = 0;
  for (const c of chunks) total += c.byteLength;
  const out = new Uint8Array(total);
  let offset = 0;
  for (const c of chunks) {
    out.set(c, offset);
    offset += c.byteLength;
  }
  if (!trimTrailingWs) return out;
  let end = out.byteLength;
  while (end > 0 && isWhitespace(out[end - 1])) end--;
  return end === out.byteLength ? out : out.subarray(0, end);
}

function bytesEqualUnescapedKey(keyBytes: number[], targetUtf8: Uint8Array): boolean {
  // keyBytes includes surrounding quotes: [0x22, ...content..., 0x22]
  if (keyBytes.length - 2 !== targetUtf8.byteLength) return false;
  for (let i = 0; i < targetUtf8.byteLength; i++) {
    if (keyBytes[i + 1] !== targetUtf8[i]) return false;
  }
  return true;
}

function matchesTargetKey(keyBytes: number[], hasEscape: boolean, targetKey: string, targetUtf8: Uint8Array): boolean {
  if (!hasEscape) {
    return bytesEqualUnescapedKey(keyBytes, targetUtf8);
  }
  try {
    const decoded = JSON.parse(textDecoder.decode(new Uint8Array(keyBytes))) as string;
    return decoded === targetKey;
  } catch {
    return false;
  }
}

const ScanPhase = {
  RootStart: 0,
  ExpectKey: 1,
  InKey: 2,
  ExpectColon: 3,
  ExpectValueStart: 4,
  InValue: 5,
} as const;
type ScanPhaseValue = (typeof ScanPhase)[keyof typeof ScanPhase];

/**
 * Streams a top-level JSON object and extracts the raw JSON bytes of `targetKey`.
 * Cancels the underlying R2 stream immediately once the property value ends.
 * Returns `null` if the key is not found or the stream is not a JSON object.
 */
export async function extractTopLevelProperty(
  stream: ReadableStream<Uint8Array>,
  targetKey: string
): Promise<Uint8Array | null> {
  const targetUtf8 = textEncoder.encode(targetKey);
  const reader = stream.getReader();

  let phase: ScanPhaseValue = ScanPhase.RootStart;
  let depth = 0;
  let inString = false;
  let escape = false;
  let keyHasEscape = false;
  let keyBytes: number[] = [];
  let matched = false;
  let valueIsContainer = false;
  let valueIsString = false;
  const captured: Uint8Array[] = [];

  try {
    while (true) {
      const { value: chunk, done } = await reader.read();
      if (done) break;
      if (!chunk || chunk.byteLength === 0) continue;

      let captureStart = matched && phase === ScanPhase.InValue ? 0 : -1;

      for (let i = 0; i < chunk.byteLength; i++) {
        const b = chunk[i];

        if (phase === ScanPhase.RootStart) {
          if (isWhitespace(b)) continue;
          if (b === BYTE_LBRACE) {
            depth = 1;
            phase = ScanPhase.ExpectKey;
            continue;
          }
          await reader.cancel();
          return null;
        }

        if (phase === ScanPhase.ExpectKey) {
          if (isWhitespace(b) || b === BYTE_COMMA) continue;
          if (b === BYTE_RBRACE) {
            await reader.cancel();
            return null;
          }
          if (b === BYTE_QUOTE) {
            keyBytes = [BYTE_QUOTE];
            keyHasEscape = false;
            escape = false;
            phase = ScanPhase.InKey;
            continue;
          }
          await reader.cancel();
          return null;
        }

        if (phase === ScanPhase.InKey) {
          keyBytes.push(b);
          if (escape) {
            escape = false;
          } else if (b === BYTE_BACKSLASH) {
            escape = true;
            keyHasEscape = true;
          } else if (b === BYTE_QUOTE) {
            matched = matchesTargetKey(keyBytes, keyHasEscape, targetKey, targetUtf8);
            keyBytes = [];
            phase = ScanPhase.ExpectColon;
          }
          continue;
        }

        if (phase === ScanPhase.ExpectColon) {
          if (isWhitespace(b)) continue;
          if (b === BYTE_COLON) {
            phase = ScanPhase.ExpectValueStart;
            continue;
          }
          await reader.cancel();
          return null;
        }

        if (phase === ScanPhase.ExpectValueStart) {
          if (isWhitespace(b)) continue;
          phase = ScanPhase.InValue;
          if (matched) {
            captureStart = i;
          }
          if (b === BYTE_LBRACE || b === BYTE_LBRACKET) {
            depth++;
            valueIsContainer = true;
            valueIsString = false;
            inString = false;
          } else if (b === BYTE_QUOTE) {
            valueIsContainer = false;
            valueIsString = true;
            inString = true;
            escape = false;
          } else {
            valueIsContainer = false;
            valueIsString = false;
            inString = false;
          }
          continue;
        }

        // ScanPhase.InValue
        if (inString) {
          if (escape) {
            escape = false;
          } else if (b === BYTE_BACKSLASH) {
            escape = true;
          } else if (b === BYTE_QUOTE) {
            inString = false;
            if (depth === 1 && valueIsString) {
              if (matched) {
                captured.push(chunk.slice(captureStart, i + 1));
                await reader.cancel();
                return concatUint8Arrays(captured);
              }
              phase = ScanPhase.ExpectKey;
            }
          }
        } else if (b === BYTE_QUOTE) {
          inString = true;
          escape = false;
        } else if (b === BYTE_LBRACE || b === BYTE_LBRACKET) {
          depth++;
        } else if (b === BYTE_RBRACE || b === BYTE_RBRACKET) {
          if (depth === 1 && !valueIsContainer) {
            // Primitive value terminated by root '}'
            if (matched) {
              if (i > captureStart) {
                captured.push(chunk.slice(captureStart, i));
              }
              await reader.cancel();
              return concatUint8Arrays(captured, true);
            }
            await reader.cancel();
            return null;
          }
          depth--;
          if (depth === 1 && valueIsContainer) {
            if (matched) {
              captured.push(chunk.slice(captureStart, i + 1));
              await reader.cancel();
              return concatUint8Arrays(captured);
            }
            phase = ScanPhase.ExpectKey;
          }
        } else if (b === BYTE_COMMA && depth === 1 && !valueIsContainer) {
          if (matched) {
            if (i > captureStart) {
              captured.push(chunk.slice(captureStart, i));
            }
            await reader.cancel();
            return concatUint8Arrays(captured, true);
          }
          phase = ScanPhase.ExpectKey;
        }
      }

      if (matched && phase === ScanPhase.InValue && captureStart >= 0) {
        captured.push(chunk.slice(captureStart));
      }
    }

    return null;
  } finally {
    reader.releaseLock();
  }
}

/**
 * Streams a top-level JSON object and produces a JSON array of its top-level keys (`["k1","k2",...]`).
 * Returns `null` if the stream is not a JSON object.
 */
export async function extractTopLevelKeys(stream: ReadableStream<Uint8Array>): Promise<Uint8Array | null> {
  const reader = stream.getReader();
  let phase: ScanPhaseValue = ScanPhase.RootStart;
  let depth = 0;
  let inString = false;
  let escape = false;
  let valueIsContainer = false;
  let valueIsString = false;
  let keyBytes: number[] = [];
  const outChunks: Uint8Array[] = [new Uint8Array([BYTE_LBRACKET])];
  const commaBuf = new Uint8Array([BYTE_COMMA]);
  let keyCount = 0;
  let sawRootObject = false;

  try {
    while (true) {
      const { value: chunk, done } = await reader.read();
      if (done) break;
      if (!chunk || chunk.byteLength === 0) continue;

      for (let i = 0; i < chunk.byteLength; i++) {
        const b = chunk[i];

        if (phase === ScanPhase.RootStart) {
          if (isWhitespace(b)) continue;
          if (b === BYTE_LBRACE) {
            sawRootObject = true;
            depth = 1;
            phase = ScanPhase.ExpectKey;
            continue;
          }
          await reader.cancel();
          return null;
        }

        if (phase === ScanPhase.ExpectKey) {
          if (isWhitespace(b) || b === BYTE_COMMA) continue;
          if (b === BYTE_RBRACE) {
            outChunks.push(new Uint8Array([BYTE_RBRACKET]));
            await reader.cancel();
            return concatUint8Arrays(outChunks);
          }
          if (b === BYTE_QUOTE) {
            keyBytes = [BYTE_QUOTE];
            escape = false;
            phase = ScanPhase.InKey;
            continue;
          }
          await reader.cancel();
          return null;
        }

        if (phase === ScanPhase.InKey) {
          keyBytes.push(b);
          if (escape) {
            escape = false;
          } else if (b === BYTE_BACKSLASH) {
            escape = true;
          } else if (b === BYTE_QUOTE) {
            if (keyCount > 0) outChunks.push(commaBuf);
            outChunks.push(new Uint8Array(keyBytes));
            keyCount++;
            keyBytes = [];
            phase = ScanPhase.ExpectColon;
          }
          continue;
        }

        if (phase === ScanPhase.ExpectColon) {
          if (isWhitespace(b)) continue;
          if (b === BYTE_COLON) {
            phase = ScanPhase.ExpectValueStart;
            continue;
          }
          await reader.cancel();
          return null;
        }

        if (phase === ScanPhase.ExpectValueStart) {
          if (isWhitespace(b)) continue;
          phase = ScanPhase.InValue;
          if (b === BYTE_LBRACE || b === BYTE_LBRACKET) {
            depth++;
            valueIsContainer = true;
            valueIsString = false;
            inString = false;
          } else if (b === BYTE_QUOTE) {
            valueIsContainer = false;
            valueIsString = true;
            inString = true;
            escape = false;
          } else {
            valueIsContainer = false;
            valueIsString = false;
            inString = false;
          }
          continue;
        }

        // ScanPhase.InValue
        if (inString) {
          if (escape) {
            escape = false;
          } else if (b === BYTE_BACKSLASH) {
            escape = true;
          } else if (b === BYTE_QUOTE) {
            inString = false;
            if (depth === 1 && valueIsString) {
              phase = ScanPhase.ExpectKey;
            }
          }
        } else if (b === BYTE_QUOTE) {
          inString = true;
          escape = false;
        } else if (b === BYTE_LBRACE || b === BYTE_LBRACKET) {
          depth++;
        } else if (b === BYTE_RBRACE || b === BYTE_RBRACKET) {
          if (depth === 1 && !valueIsContainer) {
            outChunks.push(new Uint8Array([BYTE_RBRACKET]));
            await reader.cancel();
            return concatUint8Arrays(outChunks);
          }
          depth--;
          if (depth === 1 && valueIsContainer) {
            phase = ScanPhase.ExpectKey;
          }
        } else if (b === BYTE_COMMA && depth === 1 && !valueIsContainer) {
          phase = ScanPhase.ExpectKey;
        }
      }
    }

    if (!sawRootObject) return null;
    outChunks.push(new Uint8Array([BYTE_RBRACKET]));
    return concatUint8Arrays(outChunks);
  } finally {
    reader.releaseLock();
  }
}

/**
 * Streams a DataTable JSON and builds a brief summary JSON array for supported tables
 * (`CharacterTable`, `WeaponBasicTable`, `ItemTable`), parsing only one entry object at a time.
 */
export async function extractBriefList(
  stream: ReadableStream<Uint8Array>,
  tableName: string
): Promise<Uint8Array | null> {
  const allowedFields = BRIEF_ALLOWED_FIELDS[tableName];
  if (!allowedFields) return null;

  const reader = stream.getReader();
  let phase: ScanPhaseValue = ScanPhase.RootStart;
  let depth = 0;
  let inString = false;
  let escape = false;
  let valueIsObject = false;
  let valueIsContainer = false;
  let valueIsString = false;
  let entryChunks: Uint8Array[] = [];
  const briefItems: Record<string, unknown>[] = [];

  const flushEntry = () => {
    if (!valueIsObject || entryChunks.length === 0) {
      entryChunks = [];
      return;
    }
    try {
      const raw = textDecoder.decode(concatUint8Arrays(entryChunks));
      const parsed = JSON.parse(raw) as Record<string, unknown>;
      const brief: Record<string, unknown> = {};
      for (const field of allowedFields) {
        if (Object.prototype.hasOwnProperty.call(parsed, field)) {
          brief[field] = parsed[field];
        }
      }
      briefItems.push(brief);
    } catch {
      // skip malformed entry
    }
    entryChunks = [];
  };

  try {
    while (true) {
      const { value: chunk, done } = await reader.read();
      if (done) break;
      if (!chunk || chunk.byteLength === 0) continue;

      let captureStart = valueIsObject && phase === ScanPhase.InValue ? 0 : -1;

      for (let i = 0; i < chunk.byteLength; i++) {
        const b = chunk[i];

        if (phase === ScanPhase.RootStart) {
          if (isWhitespace(b)) continue;
          if (b === BYTE_LBRACE) {
            depth = 1;
            phase = ScanPhase.ExpectKey;
            continue;
          }
          await reader.cancel();
          return null;
        }

        if (phase === ScanPhase.ExpectKey) {
          if (isWhitespace(b) || b === BYTE_COMMA) continue;
          if (b === BYTE_RBRACE) {
            await reader.cancel();
            return briefItems.length > 0 ? textEncoder.encode(JSON.stringify(briefItems)) : null;
          }
          if (b === BYTE_QUOTE) {
            escape = false;
            phase = ScanPhase.InKey;
            continue;
          }
          await reader.cancel();
          return null;
        }

        if (phase === ScanPhase.InKey) {
          if (escape) {
            escape = false;
          } else if (b === BYTE_BACKSLASH) {
            escape = true;
          } else if (b === BYTE_QUOTE) {
            phase = ScanPhase.ExpectColon;
          }
          continue;
        }

        if (phase === ScanPhase.ExpectColon) {
          if (isWhitespace(b)) continue;
          if (b === BYTE_COLON) {
            phase = ScanPhase.ExpectValueStart;
            continue;
          }
          await reader.cancel();
          return null;
        }

        if (phase === ScanPhase.ExpectValueStart) {
          if (isWhitespace(b)) continue;
          phase = ScanPhase.InValue;
          if (b === BYTE_LBRACE) {
            depth++;
            valueIsObject = true;
            valueIsContainer = true;
            valueIsString = false;
            inString = false;
            entryChunks = [];
            captureStart = i;
          } else if (b === BYTE_LBRACKET) {
            depth++;
            valueIsObject = false;
            valueIsContainer = true;
            valueIsString = false;
            inString = false;
          } else if (b === BYTE_QUOTE) {
            valueIsObject = false;
            valueIsContainer = false;
            valueIsString = true;
            inString = true;
            escape = false;
          } else {
            valueIsObject = false;
            valueIsContainer = false;
            valueIsString = false;
            inString = false;
          }
          continue;
        }

        // ScanPhase.InValue
        if (inString) {
          if (escape) {
            escape = false;
          } else if (b === BYTE_BACKSLASH) {
            escape = true;
          } else if (b === BYTE_QUOTE) {
            inString = false;
            if (depth === 1 && valueIsString) {
              phase = ScanPhase.ExpectKey;
            }
          }
        } else if (b === BYTE_QUOTE) {
          inString = true;
          escape = false;
        } else if (b === BYTE_LBRACE || b === BYTE_LBRACKET) {
          depth++;
        } else if (b === BYTE_RBRACE || b === BYTE_RBRACKET) {
          if (depth === 1 && !valueIsContainer) {
            await reader.cancel();
            return briefItems.length > 0 ? textEncoder.encode(JSON.stringify(briefItems)) : null;
          }
          depth--;
          if (depth === 1 && valueIsContainer) {
            if (valueIsObject && captureStart >= 0) {
              entryChunks.push(chunk.slice(captureStart, i + 1));
              flushEntry();
              captureStart = -1;
            }
            valueIsObject = false;
            phase = ScanPhase.ExpectKey;
          }
        } else if (b === BYTE_COMMA && depth === 1 && !valueIsContainer) {
          phase = ScanPhase.ExpectKey;
        }
      }

      if (valueIsObject && phase === ScanPhase.InValue && captureStart >= 0) {
        entryChunks.push(chunk.slice(captureStart));
      }
    }

    return briefItems.length > 0 ? textEncoder.encode(JSON.stringify(briefItems)) : null;
  } finally {
    reader.releaseLock();
  }
}
