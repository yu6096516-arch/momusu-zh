# UI 热路径性能说明（v1.6 之后）

> 记录 2026-12-05 这一轮针对「打开人物详细页会卡」的修复：根因、改动、实测数据、
> 以及以后怎么不把它改回去。

## 一句话结论

不是字体、不是网络。是**界面翻译的查找热路径**写成了「每条文本都重走一遍场景树 +
全扫 174 张路径规则表」。人物详细页是整个 UI 里文本节点最多、还带定时刷新数值的一屏，
所以第一个撑不住的就是它。

---

## 一、卡在哪儿

调用链：游戏每设置一条 TMP 文本 → `monmusu_cn_shim.js` 的 `handleUi()` →
`resolveUi()` → `monmusu_cn_ui_index.js` 的 `lookupLazy()`。

### 1. 层级路径没有任何缓存

WebGL 里拿不到现成的层级路径，只能顺着 Transform 一级级往上爬：

```
Component::get_transform → Transform::get_parent → Object::get_name → 读 Il2CppString
```

`buildPath()` 每次从组件爬到 Canvas 根，7 层左右 = **7 次 wasm 重入 + 7 次字符串读取**。
而 `readSource()` / `alive()` 每次都 `new DataView(mem.buffer)`——
人物详情页一屏 150+ 条文本，进一次页面就是上千次 DataView 分配。

### 2. 174 张路径规则表，每条文本全扫两遍

`matchTables()` 先对 174 条规则逐个 `pathMatches(fullPath, rule)`，
而 `pathContains()` 内部对**两个参数都调 `toLowerCase()`**——
同一条 100 多字符的层级路径在一轮里被复制、转小写 **174 次**。
第一轮找不到候选，还要再对 174 条规则算一次「尾部重合段数」，
`sharedTail()` 里又是 `toLowerCase().split('/')`，路径再被切 174 次。

### 3. 数字字符串扫 143 个模板头

`couldMatchPath()` 里凡是带数字的原文（`Lv.100`、`12/30`、`攻撃力 999`……）
都要和 143 个模板首字面量逐个 `lastIndexOf`。详情页这类文本成片出现。

### 4. 全是重复劳动

同一屏的「攻撃力 / 防御力 / スキル / レベル」在每次重绘、每次数值滚动时
都会重新走一遍 global 表 + sub 表 + names 表 + 两张模板表。
这些结果**只跟原文有关**，跟它长在哪个组件上无关，却一条都没缓存。

合起来：进一次人物详情页，几十万次字符串操作 + 上千次 wasm 重入，全挤在同一帧。

---

## 二、改了什么

### `monmusu_cn_ui_index.js`

| 位置 | 原来 | 现在 |
|---|---|---|
| `pathContains` / `pathMatches` | 每次调用对路径和规则各 `toLowerCase()` | 拆出 `*Lower` 版本；路径只小写一次，规则的 `lower` 建表时预存 |
| `matchTables` | 174 条规则全扫，失败再全扫一次算尾部 | 规则 `segs`（小写分段）预切；增加 `fullPath → 候选表` 缓存；借用标记挂在数组上，`pathBorrowed` 计数口径不变 |
| `couldMatchPath` | 143 个模板头线性扫 + 正则判数字 | 模板头按首字符分桶（一次 Map 命中）；数字检测改手写字符循环 |
| `lookupLazy` | 一条函数走全部逻辑 | 拆出 `lookupBody`，外层加「与路径无关」的结果缓存 |
| `stripLayoutTags` / `normalizeSubSkillKey` | 每条文本都跑正则 | memo（纯函数） |

**缓存的正确性边界**（最容易写错的地方）：
只有「原文本身、以及它 trim 之后的形态，都不可能被任何路径规则命中」时，结果才进缓存。
否则一旦在某次「拿不到层级路径」的调用里记下 null，同一个字面量在有路径的组件上就永远查不到。
`trimCouldReachPath()` 专门做这个判定——它挡掉了一类真实会发生的回归。

### `monmusu_cn_shim.js`

| 位置 | 原来 | 现在 |
|---|---|---|
| `readSource` / `writeChars` / `alive` / `u32` | 每次 `new DataView(mem.buffer)` | 复用同一个 DataView，`memory.grow` 换了 buffer 才重建 |
| `buildPath` | 每次都爬完整层级 | 按组件缓存路径；命中时用 1 次 `get_transform` 校验 |
| `resolveUi` | 每条文本分配一个 3 元素统计数组 | 只在开了 uiTrace 时分配 |
| `uiProbe` | 读缓存 | 诊断时强制重新爬 |

路径缓存为什么用 Transform 指针校验：Unity 对象池会把回收的组件指针交给新对象复用，
但新对象的 Transform 是另一个指针，一比对就失效。比朴素 TTL 准，而且只要 1 次调用。

新增可观测字段 `uiStats.pathCached`。

### 没有动的地方

`applyFontToOwner()` / `ensureFont()` 不是热点：bootstrap 里 `uiFontUnify` 默认关，
`applyFontToOwner()` 第一行就 `return` 了。字体安装是**一次性**的，不要在这上面找卡顿。

也没有引入新的 wasm import、没改 element-table 槽位、没碰字体安装，
所以和构建签名、双分支（DMM / FANZA）配置完全解耦。

---

## 三、实测

合成数据：174 张路径表、58427 条 global、1200 条 names、1133 条模板，
520 条 UI 文本流（命中 / 借用 / 模板 / miss 按真实比例混），同一 Node 引擎，对照组是 v1.6 原文件。

| 场景 | v1.6 原版 | 优化后 | 提升 |
|---|---|---|---|
| 同一屏重复重绘（6 轮 × 520 条） | 82~93 ms（26~30 µs 每条） | 1.9~2.2 ms（0.6~0.7 µs 每条） | **40× 左右** |
| 每条都换新组件路径（1600 条，无缓存可命中） | 99~114 ms（62~71 µs 每条） | 3.7~3.9 ms（2.3~2.4 µs 每条） | **27~29×** |
| 层级路径重建（24 组件 × 60 次重绘 = 1440 次） | 爬树 1440 次 | 爬树 **24** 次 | 约 3× |

第二行对应「第一次打开一个没打开过的角色」，第一行对应「打开后滚动 / 数值刷新」。

**答案一致性**：1.2 万 ~ 2 万条随机用例（富文本标签、CRLF、尾随空白、全角数字、
超长描述、空串、纯空白、已知译文）对比原版，**逐字节 0 差异**；
`stats` 的 hits / misses / pathHits / pathBorrowed 也完全一致，原有诊断口径没变。

复现方式：本地用 Node 跑一份 `orig/` 旧文件做对照（bench 脚本不入库，
需要时找维护者要 `bench_ui_index.js` / `bench_shim_path.js` / `bench_fuzz.js`）。

---

## 四、现场怎么确认

游戏页面 F12 → Console：

```js
__monmusuCnBridge.uiStats
//   probes      每条文本都会 +1
//   pathWalks   真正爬了场景树的次数——应该远小于 probes
//   pathCached  从组件缓存里拿到的次数
__monmusuCnBridge.pathState()          // 'ok' 才说明路径规则在跑
__monmusuCnBridge.getUiIndex().stats   // pathLookups / pathBorrowed / lastRule
```

进一次人物详细页看 `pathWalks` 的增量：

- 修复前：≈ 文本条数（150+），切页、刷新再各加一遍
- 修复后：**每个组件只爬一次**，同屏第二次重绘基本 0 增长，全进 `pathCached`

### 还是卡就二分

```js
// 彻底不爬场景树，只用 global 表（部分控件回日文，但页面一定不卡）
localStorage.setItem('monmusu_cn.uiPath', '0'); location.reload();
localStorage.removeItem('monmusu_cn.uiPath'); location.reload();   // 恢复

// 关掉运行时字体安装（一次性开销，只影响首屏那一下）
localStorage.setItem('monmusu_cn.uiFont', '0'); location.reload();
```

`monmusu_cn.uiPath=0` 之后依然卡，那卡的就不是翻译，
是 prefab 实例化或 TMP 首次排版——去 Performance 面板看 Scripting / Rendering 占比。

---

## 五、取舍

- **缓存有上限**：路径无关结果 20000 条，规则候选 4096 条，组件层级路径 1024 个，
  标签剥离表 8192 条。超了按插入顺序淘汰，长会话不会无限涨内存。
- **层级路径缓存可能误中一次**：只有「组件指针被复用，且新组件恰好挂在同一个 Transform 上」
  才会发生，概率极低；就算发生，代价是那个控件用错一次路径规则，下一帧重建就自愈。
  要绝对保守，把 `buildPath` 里的 `cached.xf === t` 改成恒 false，行为回到原版，性能也回到原版。
- **改缓存的判定条件时，先跑差分测试**。这次第一版缓存把「trim 后才命中路径规则」的字符串
  当成了路径无关，导致这类文本在某次无路径的调用后永久变回日文。
  规则是：**结果的任何一个分支可能用到 getPath，它就不能进路径无关缓存。**
