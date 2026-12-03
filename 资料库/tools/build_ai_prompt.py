#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""生成「标准翻译提示词」——把术语库 + 风格规则 + 待译条目打包成一份可直接喂给 AI 的 md。

用法：
    # 1) 从 F8 快照 / missing.json / 新版本 JSON 里导出待译条目到一个 items.json
    #    {"items":[{"jp":"日文原文","ref":"（可选）已有译法"}]}
    python tools/build_ai_prompt.py --items items.json --out prompt.md

    # 2) 条目多时按批切分（默认 150 条一批）
    python tools/build_ai_prompt.py --items items.json --out prompt.md --batch 150

产物：prompt.md（单批）或 prompt-01.md / prompt-02.md ...（分批）

注意：这就是本项目「以后翻译都按这个标准」的落地方式——
      任何人、任何 AI，拿到的都是同一份术语表 + 同一套规则 + 同一套输出格式。
"""
from __future__ import annotations

import argparse
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
LIB = os.path.dirname(HERE)

RULES = """## 一、身份与目标

你是《魔物娘TD》（モンスター娘TDX）简体中文汉化的专职译者。译风基准是 Berumic 项目的
Yoshinochan 译笔。优先级：**译名 > 术语 > 风格**。译名表里有的必须照表，不许自创。

## 二、硬规则（违反即不合格）

1. 省略号用 `……`，绝不许 `...`；拖音用全角 `～`；停顿 `——`；单字拖长 `—`。
2. 引用、能力名、章节名用 `『』`，**本作不用 `「」`**。`！？` 连写不留空格。句尾用中文全角 `。`。
3. 破折号/省略号处不要补原文没有的语气词。
4. 「您」只给神明与上位者，平辈一律「你」。
5. 本作统一「魔物娘」「魔物」，不写「怪物」。
6. `ご主人さま／ご主人様` 一律 **主人**，绝不写「主人大人」；`ご主人くん` 只有铃用「主人君」。
7. `〇〇さん` → 〇〇小姐；`〇〇ちゃん` → 〇〇酱；`〇〇っち／ちん` → 〇〇亲；`様` → 大人（主人除外）。
8. 语尾口癖：`でし／っす` → ～的说、`ペン` → ～嘎、`わん` → ～汪、`にゃん` → ～喵、`ジャン` → ～锵。
9. `<num>`、`[0,1,0]`、`[MAG,2,0]`、`[duration]`、`[awaked,+3%]` 等**原样保留，一个字符都不许改**。
10. `<color=…>`、`<link="…">…</link>`、`<size=…>`、`<ruby=…>` 保留；`link="…"` 里的键**不翻**，标签内显示文本要翻。
11. **换行数必须与原文完全一致**（`\\n` 个数、空行照抄）。
12. **值里绝不许出现 `<font>` 标签**（源文有也只说明键要带）。
13. 全角 `％`、半角 `%`、`×`、`x` 保持原文形式；括号种类照抄。
14. 拟声词用叠词口语化；拟态词可四字排比；成语可本地化；但不许改动作、改数值、改性格。
15. R18 词按术语表直译层：おちんちん→鸡巴（粗口）/肉棒（旁白）、おまんこ→小穴、イく→射出来、射精→射精。
"""

OUTPUT_SPEC = """## 四、输出格式（严格遵守）

只输出纯 JSON，不要 markdown 代码块、不要解释：

```json
{"results":[{"i":0,"cn":"译文"},{"i":1,"cn":"译文"}]}
```

- `i` 与下面条目编号一一对应，从 0 连续到最后一条，不许缺、不许乱序；
- 条数必须正好 %d 条；
- `cn` 里如有换行，写成 `\\n` 两字符转义；
- 不许合并条目、不许漏译、不许补解释。
"""


def load_gloss():
    p = os.path.join(LIB, "01-名词对照表.json")
    with open(p, encoding="utf-8") as f:
        return json.load(f)


def gloss_md(gloss):
    out = ["## 三、译名与术语表（照表执行）", ""]
    for sec in ("人名", "地名", "术语"):
        if sec not in gloss:
            continue
        out.append("### %s" % sec)
        out.append("")
        out.append("| 日文 | 中文 |")
        out.append("|---|---|")
        for ja, zh in gloss[sec].items():
            out.append("| %s | %s |" % (ja, zh))
        out.append("")
    return "\n".join(out)


def build(items, batch):
    gloss = load_gloss()
    head = ["# 魔物娘TD 汉化 · 标准翻译任务", "", RULES, "", gloss_md(gloss)]
    chunks = [items[i:i + batch] for i in range(0, len(items), batch)] or [[]]
    docs = []
    for bi, chunk in enumerate(chunks, 1):
        lines = list(head)
        lines.append("## 待译条目（本批 %d 条）" % len(chunk))
        lines.append("")
        for i, it in enumerate(chunk):
            jp = it["jp"] if isinstance(it, dict) else it
            ref = it.get("ref", "") if isinstance(it, dict) else ""
            lines.append("### %d" % i)
            lines.append("日文：%s" % jp.replace("\n", "\\n"))
            if ref:
                lines.append("已有译法（直接沿用）：%s" % ref.replace("\n", "\\n"))
            lines.append("")
        lines.append(OUTPUT_SPEC % len(chunk))
        docs.append("\n".join(lines))
    return docs


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--items", required=True, help="items.json：{\"items\":[{\"jp\":\"…\"}]} 或纯数组")
    ap.add_argument("--out", required=True, help="输出 md 路径（分批时自动加 -01/-02 后缀）")
    ap.add_argument("--batch", type=int, default=150)
    args = ap.parse_args()

    with open(args.items, encoding="utf-8") as f:
        data = json.load(f)
    items = data["items"] if isinstance(data, dict) else data

    docs = build(items, args.batch)
    if len(docs) == 1:
        open(args.out, "w", encoding="utf-8", newline="\n").write(docs[0])
        print("写出 %s（%d 条）" % (args.out, len(items)))
    else:
        base, ext = os.path.splitext(args.out)
        for i, doc in enumerate(docs, 1):
            p = "%s-%02d%s" % (base, i, ext or ".md")
            open(p, "w", encoding="utf-8", newline="\n").write(doc)
            print("写出 %s" % p)
        print("共 %d 批 / %d 条" % (len(docs), len(items)))


if __name__ == "__main__":
    main()
