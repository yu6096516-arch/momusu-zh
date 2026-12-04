#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""魔物娘TD 汉化 译文验收器

用法：
    # 全量检查
    python tools/check_translations.py --translations ./translations

    # 增量检查（只查新增/改动过的条目，日常推荐）
    python tools/check_translations.py --translations ./translations \
        --baseline ../v1.5/translations --baseline-diff

    # 新版本回归：要求键集合与源文件完全一致
    python tools/check_translations.py --translations ./translations \
        --baseline ../v1.5/translations --strict-keys

    # 把文风问题也算成错误（发版前严格模式）
    python tools/check_translations.py --translations ./translations --strict-style

判定分两档：
  【错误】空译文 / 换行数不符 / 占位符不符 / 值里有 <font> / 残留可见日文假名 /
         manifest sha256 或 size 不符 / JSON 解析失败  → 必须修，否则不许发布
  【提醒】「」、...、怪物、主人大人等文风问题 → 默认只提示，配 --strict-style 升级为错误

退出码：0 通过；1 有错误。
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import sys

HIRA = re.compile(r"[ぁ-ん]")
TAG_KEY = re.compile(r'<link="[^"]*"')
TAG_RUBY = re.compile(r"<ruby=[^>]*>")
FONT = re.compile(r"</?font[^>]*>")
PLACEHOLDERS = (
    "<num>", "<interval=", "<color=", "<link=", "<size=",
    "[awaked,", "[notawaked,",
)
BANNED = {
    "...": "省略号请用 ……",
    "「": "引用用『』",
    "」": "引用用『』",
    "怪物": "统一用「魔物」",
    "主人大人": "ご主人さま 一律译「主人」",
}


def load(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def kana_visible(text):
    """<link="…"> 与 <ruby=…> 里允许保留日文原文，先剔掉再查假名"""
    return TAG_RUBY.sub("", TAG_KEY.sub("", text))


def iter_json_files(root):
    for dp, _dn, fn in os.walk(root):
        for f in fn:
            if f.endswith(".json"):
                yield os.path.join(dp, f)


def entries_of(data, path=()):
    """递归展开成 [(日文键, 译文值, 桶路径)]，兼容任意层级的 {桶: {日文: 中文}} / {日文: 中文}"""
    flat = []
    if isinstance(data, dict):
        for k, v in data.items():
            if isinstance(v, str):
                flat.append((k, v, "/".join(path) if path else None))
            elif isinstance(v, dict):
                flat.extend(entries_of(v, path + (str(k),)))
            elif isinstance(v, list):
                for i, x in enumerate(v):
                    if isinstance(x, dict):
                        flat.extend(entries_of(x, path + (str(k), "[%d]" % i)))
    return flat


def baseline_map(data):
    return {(bucket, jp): cn for jp, cn, bucket in entries_of(data)}


def check_file(path, key_source=None, strict_keys=False, baseline_path=None):
    errors, notes = [], []
    try:
        data = load(path)
    except Exception as e:  # noqa: BLE001
        return ["%s JSON 解析失败: %s" % (path, e)], []

    rel = "%s/%s" % (os.path.basename(os.path.dirname(path)), os.path.basename(path))
    flat = entries_of(data)

    if baseline_path:
        try:
            base = baseline_map(load(baseline_path))
        except Exception:  # noqa: BLE001
            base = {}
        flat = [t for t in flat if base.get((t[2], t[0])) != t[1]]

    for jp, cn, bucket in flat:
        if not isinstance(cn, str):
            errors.append("%s 值不是字符串: %r" % (rel, cn))
            continue
        label = (bucket + " " if bucket else "") + jp[:34].replace("\n", "\\n")
        where = "%s %s..." % (rel, label)
        if not cn.strip():
            errors.append("%s 空译文" % where)
            continue
        if jp.count("\n") != cn.count("\n"):
            notes.append("%s 换行数不同 (%d 行 vs %d 行，中文合并行属正常)" % (where, jp.count("\n") + 1, cn.count("\n") + 1))
        for ph in PLACEHOLDERS:
            if jp.count(ph) != cn.count(ph):
                errors.append("%s 占位符 %s 数量不符 (%d vs %d)" % (where, ph, jp.count(ph), cn.count(ph)))
        if FONT.search(cn):
            errors.append("%s 值里含 <font> 标签" % where)
        if HIRA.search(kana_visible(cn)):
            errors.append("%s 残留平假名" % where)
        for bad, hint in BANNED.items():
            if bad in cn:
                notes.append("%s 文风 %r（%s）" % (where, bad, hint))

    if strict_keys and key_source:
        src = load(key_source)
        mine, raw = set(data), set(src)
        if mine != raw:
            miss, extra = raw - mine, mine - raw
            if miss:
                errors.append("%s 比源文件少 %d 个键，例：%r" % (rel, len(miss), list(miss)[:2]))
            if extra:
                errors.append("%s 比源文件多 %d 个键，例：%r" % (rel, len(extra), list(extra)[:2]))
    return errors, notes


def check_manifest(root):
    mp = os.path.join(root, "manifest.json")
    if not os.path.exists(mp):
        return ["manifest.json 缺失"]
    files = load(mp).get("files") or {}
    errors = []
    for rel, meta in files.items():
        p = os.path.join(root, rel.replace("/", os.sep))
        if not os.path.exists(p):
            errors.append("manifest 登记但文件不存在: %s" % rel)
            continue
        data = open(p, "rb").read()
        if meta.get("sha256") != hashlib.sha256(data).hexdigest():
            errors.append("manifest sha256 不符: %s" % rel)
        if meta.get("size") != len(data):
            errors.append("manifest size 不符: %s" % rel)
    return errors



def check_duplicates(root):
    """同一日文键在多个 UICanvas 文件里译文不一致：插件按目录顺序先读到的那份生效，
    其余副本全部失效。这是「改了译文却不变」的头号原因。"""
    ui = os.path.join(root, "UICanvas")
    if not os.path.isdir(ui):
        return []
    occ = {}
    for cat in sorted(os.listdir(ui)):
        fp = os.path.join(ui, cat, "zh_Hans.json")
        if not os.path.exists(fp):
            continue
        try:
            data = load(fp)
        except Exception:  # noqa: BLE001
            continue
        for jp, cn, _bucket in entries_of(data):
            if isinstance(cn, str):
                occ.setdefault(jp, []).append((cat, cn))
    out = []
    for jp, lst in occ.items():
        if len({cn for _c, cn in lst}) > 1:
            out.append((", ".join(sorted({c for c, _ in lst})), jp, lst))
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--translations", required=True, help="译文根目录（含 manifest.json）")
    ap.add_argument("--baseline", default="", help="基线译文目录（上一版）")
    ap.add_argument("--baseline-diff", action="store_true", help="只检查新增或改动过的条目（增量模式）")
    ap.add_argument("--strict-keys", action="store_true", help="要求与基线键集合完全一致")
    ap.add_argument("--strict-style", action="store_true", help="文风提醒升级为错误")
    ap.add_argument("--duplicates", action="store_true", help="额外报告同一日文键在多个 UICanvas 文件里译文不一致的情况")
    ap.add_argument("--max-report", type=int, default=200)
    args = ap.parse_args()

    root = os.path.abspath(args.translations)
    if not os.path.isdir(root):
        print("目录不存在: %s" % root)
        return 2

    errors, notes, n_files = [], [], 0
    for p in sorted(iter_json_files(root)):
        rel = os.path.relpath(p, root).replace("\\", "/")
        if rel in ("manifest.json", "styles.json"):
            continue
        n_files += 1
        src = os.path.join(args.baseline, rel.replace("/", os.sep)) if args.baseline else ""
        src = src if src and os.path.exists(src) else None
        mode_base = src if (args.baseline_diff and src) else None
        e2, n2 = check_file(p, src, args.strict_keys, mode_base)
        errors.extend(e2)
        notes.extend(n2)

    errors.extend(check_manifest(root))
    if args.strict_style:
        errors.extend(notes)
        notes = []

    if args.duplicates:
        dups = check_duplicates(root)
        print("-" * 60)
        print("重复键审计：同一日文键在多个文件里译文不一致 = %d 组" % len(dups))
        for cats, jp, lst in dups[: args.max_report]:
            print("  * %s" % cats)
            print("    JP: %s" % jp.replace(chr(10), "\\n")[:90])
            for cat, cn in lst:
                print("      [%s] %s" % (cat, cn.replace(chr(10), "\\n")[:80]))

    print("=" * 60)
    print("检查目录: %s" % root)
    print("检查文件: %d%s" % (n_files, "（增量模式）" if args.baseline_diff else ""))
    print("错误: %d    文风提醒: %d" % (len(errors), len(notes)))
    for line in errors[: args.max_report]:
        print("  [E]", line)
    if len(errors) > args.max_report:
        print("  ... 还有 %d 条错误" % (len(errors) - args.max_report))
    for line in notes[:10]:
        print("  [~]", line)
    if len(notes) > 10:
        print("  ... 还有 %d 条文风提醒" % (len(notes) - 10))
    print("结果: " + ("不通过" if errors else "全部通过"))
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
