#!/usr/bin/env python3
"""Compare real HTTP gzip downloads with the original Unity WebGL bytes."""
import argparse
import gzip
import hashlib
import json
import time
import urllib.request


def fetch(url, encoding):
    request = urllib.request.Request(url, headers={"Accept-Encoding": encoding})
    started = time.monotonic()
    with urllib.request.urlopen(request, timeout=120) as response:
        body = response.read()
        content_encoding = response.headers.get("Content-Encoding", "identity")
    return body, content_encoding, round(time.monotonic() - started, 3)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("base_url")
    parser.add_argument("--output", help="Optional JSON report path")
    args = parser.parse_args()
    rows = []
    for name in ("static.data", "static.wasm", "static.framework.js"):
        url = args.base_url.rstrip("/") + "/Build/" + name
        original, plain_encoding, plain_seconds = fetch(url, "identity")
        compressed, encoding, compressed_seconds = fetch(url, "gzip")
        if plain_encoding != "identity" or encoding != "gzip":
            raise SystemExit(f"Unexpected encoding for {name}: {plain_encoding}, {encoding}")
        decoded = gzip.decompress(compressed)
        digest = hashlib.sha256(original).hexdigest()
        if hashlib.sha256(decoded).hexdigest() != digest:
            raise SystemExit(f"Decompressed data mismatch: {name}")
        rows.append({"file": name, "original_bytes": len(original),
                     "gzip_bytes": len(compressed), "sha256": digest,
                     "identity_seconds": plain_seconds, "gzip_seconds": compressed_seconds,
                     "decoded_matches_original": True})
    before = sum(row["original_bytes"] for row in rows)
    after = sum(row["gzip_bytes"] for row in rows)
    report = {"base_url": args.base_url, "files": rows,
              "total_original_bytes": before, "total_gzip_bytes": after,
              "reduction_percent": round(100 * (1 - after / before), 2)}
    output = json.dumps(report, ensure_ascii=False, indent=2)
    print(output)
    if args.output:
        with open(args.output, "w", encoding="utf-8") as target:
            target.write(output + "\n")


if __name__ == "__main__":
    main()
