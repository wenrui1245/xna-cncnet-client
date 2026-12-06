#!/usr/bin/env python3
"""Ergo auth script. Only the dedicated ergo user can read the internal credential."""
import json
from pathlib import Path
import sys
import urllib.request


def main():
    try:
        data = json.loads(sys.stdin.readline(8192))
        key = json.loads(Path("/etc/wod-api/irc-auth.json").read_text())["INTERNAL_KEY"]
        body = json.dumps({name: data.get(name, "") for name in ("accountName", "passphrase", "ip")}).encode()
        req = urllib.request.Request("http://127.0.0.1:8090/internal/verify", data=body,
                                     headers={"Content-Type": "application/json", "X-Wod-Internal-Key": key})
        # Internal auth must not use a system or environment HTTP proxy.
        with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(req, timeout=7) as response:
            result = json.loads(response.read(8192))
        print(json.dumps({key: result[key] for key in ("success", "accountName") if key in result}))
    except Exception:
        print(json.dumps({"success": False, "error": "Authentication unavailable"}))


if __name__ == "__main__":
    main()
