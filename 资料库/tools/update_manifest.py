#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""重算 manifest.json（sha256 + size + generatedAt）

用法：
    python tools/update_manifest.py --translations ./translations
    python tools/update_manifest.py --translations ./translations --add-missing   # 把磁盘上多出来的 json 也登记进去
    python tools/update_manifest.py --translations ./translations --prune         # 把磁盘上已删除的条目清掉

说明：插件按 manifest 做增量同步，改过任何译文文件都必须重算，否则客户端不会更新。
"""
from __future__ import annotations

import argparse
import datetime
import hashlib
import json
import os
import sys


def sha256(path):
    return hashlib.sha256(open(path, "rb").read()).hexdigest()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--translations", required=True)
    ap.add_argument("--add-missing", action="store_true", help="磁盘上存在但 manifest 没登记的 json 一并登记")
    ap.add_argument("--prune", action="store_true", help="manifest 里登记但磁盘已不存在的条目删除")
    ap.add_argument("--commit", default="local", help="写进 manifest 的 commit 标记")
    args = ap.parse_args()

    root = os.path.abspath(args.translations)
    mp = os.path.join(root, "manifest.json")
    if not os.path.exists(mp):
        print("找不到 manifest.json：%s" % mp)
        return 2

    with open(mp, encoding="utf-8") as f:
        man = json.load(f)
    files = man.setdefault("files", {})

    changed = added = pruned = 0
    for rel, meta in files.items():
        p = os.path.join(root, rel.replace("/", os.sep))
        if not os.path.exists(p):
            if args.prune:
                files.pop(rel, None)
                pruned += 1
            continue
        h, s = sha256(p), os.path.getsize(p)
        if meta.get("sha256") != h or meta.get("size") != s:
            meta["sha256"], meta["size"] = h, s
            changed += 1

    if args.add_missing:
        for dp, _dn, fn in os.walk(root):
            for f in fn:
                if not f.endswith(".json"):
                    continue
                p = os.path.join(dp, f)
                rel = os.path.relpath(p, root).replace("\\", "/")
                if rel in ("manifest.json",) or rel in files:
                    continue
                files[rel] = {"sha256": sha256(p), "size": os.path.getsize(p)}
                added += 1

    man["generatedAt"] = datetime.datetime.now(datetime.timezone.utc).isoformat()
    man["commit"] = args.commit
    with open(mp, "w", encoding="utf-8", newline="\n") as f:
        json.dump(man, f, ensure_ascii=False, indent=2)

    print("manifest: 更新 %d，新增 %d，删除 %d，总条目 %d" % (changed, added, pruned, len(files)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
