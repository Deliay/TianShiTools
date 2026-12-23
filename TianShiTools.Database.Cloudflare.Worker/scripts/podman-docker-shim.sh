#!/usr/bin/env bash
# Compatibility shim so Wrangler's Docker CLI invocations work seamlessly with Podman:
# - Strips Docker BuildKit-only flags (--provenance*, --load)
# - Materializes `-f -` (Dockerfile on stdin) into a temporary file
# - Forces Docker v2s2 manifest format (--format docker on build, --format v2s2 on push)
# - Captures the exact remote pushed digest via `--digestfile` on `push` and returns it
#   when Wrangler runs `image inspect ... RepoDigests`, fixing Podman's uncompressed-digest mismatch.
set -euo pipefail

DIGEST_FILE="/tmp/wrangler-podman-last-push.digest"
REF_FILE="/tmp/wrangler-podman-last-push.ref"

args=()
tmp_dockerfile=""
cleanup() {
  if [[ -n "$tmp_dockerfile" && -f "$tmp_dockerfile" ]]; then
    rm -f "$tmp_dockerfile"
  fi
}
trap cleanup EXIT

subcmd="${1:-}"

i=1
while [[ $i -le $# ]]; do
  arg="${!i}"
  case "$arg" in
    --provenance=*)
      ;;
    --provenance)
      i=$((i + 1))
      ;;
    --load)
      ;;
    -f|--file)
      next_i=$((i + 1))
      next_arg="${!next_i:-}"
      if [[ "$next_arg" == "-" ]]; then
        tmp_dockerfile="$(mktemp /tmp/wrangler-dockerfile-XXXXXX)"
        cat > "$tmp_dockerfile"
        args+=("-f" "$tmp_dockerfile")
        i=$((i + 1))
      else
        args+=("$arg")
      fi
      ;;
    *)
      args+=("$arg")
      ;;
  esac
  i=$((i + 1))
done

if [[ "$subcmd" == "build" ]]; then
  exec /usr/bin/podman build --format docker "${args[@]:1}"
elif [[ "$subcmd" == "push" ]]; then
  target_ref="${args[$((${#args[@]} - 1))]}"
  rm -f "$DIGEST_FILE" "$REF_FILE"
  /usr/bin/podman push --format v2s2 --digestfile "$DIGEST_FILE" "${args[@]:1}"
  printf '%s' "$target_ref" > "$REF_FILE"
  exit 0
elif [[ "$subcmd" == "image" && "${2:-}" == "inspect" ]]; then
  joined=" ${args[*]} "
  if [[ "$joined" == *"RepoDigests"* && -f "$DIGEST_FILE" && -f "$REF_FILE" ]]; then
    pushed_ref="$(cat "$REF_FILE")"
    pushed_digest="$(tr -d '[:space:]' < "$DIGEST_FILE")"
    if [[ -n "$pushed_digest" && "$joined" == *" $pushed_ref "* ]]; then
      repo_only="${pushed_ref%:*}"
      printf '["%s@%s"]\n' "$repo_only" "$pushed_digest"
      exit 0
    fi
  fi
  exec /usr/bin/podman "${args[@]}"
else
  exec /usr/bin/podman "${args[@]}"
fi
