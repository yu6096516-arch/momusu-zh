# MMTD.PerfPatch —— 汉化插件调度性能补丁

独立 BepInEx 插件，只改**调度**，不改翻译、样式和字体。
目标是消除「打开人物详细页卡一到两秒」。

主插件 `MonsterMusumeTDMod.dll` 保持与官方版本逐字节相同，本补丁通过 Harmony
反射挂上去；找不到目标方法就放弃安装，游戏回到原版行为。

---

## 它解决什么

原版把一次切页产生的几百条待翻译文本攒进队列，然后在**同一帧**里全部处理完。
单条文本要过 171 条样式规则的大小写不敏感 `Contains`、按需 `new Material`、
再让 TextMeshPro 重排，实测单条约 5 ms。

实测日志（主插件自带 UI 性能日志）：

```
UI work (5s): requests=4182, merged=1749, processed=355,
              processingMs=1838.03, peakRefreshMs=1728.29, peakDiscoveryMs=0.34
```

`peakDiscoveryMs` 0.34 ms → 扫描不是瓶颈；`peakRefreshMs` 1728 ms 就是那一帧冻住的时间。

---

## 三个补丁点

| 目标 | 做法 |
|---|---|
| `UiCanvasTranslationScanner.RefreshPendingTexts` | 换成预算版：每帧最多 `MaxProcessPerFrame` 条、单帧最多 `MaxBatchMilliseconds` 毫秒，**没处理完的条目留在原队列**，下一帧继续 |
| `UiCanvasTranslationScanner.RefreshTrackedUnitDetailTexts` | 从「每次全量」改成每 `TrackedIntervalFrames` 帧扫 `TrackedBatchSize` 条，游标轮转 |
| `UiStyleManager.SyncAllUnderlayLayers` | 描边副本全量同步从每帧改为每 `UnderlayIntervalFrames` 帧 |

v1.1 曾经用「拦截 ProcessText + 反射重排队」，会产生每帧几百次重排队风暴，已废弃。
v2.0 不补 `ProcessText`、不补 `GetHierarchyPath`，翻译与样式代码一行没动。

---

## 构建

需要 .NET SDK 6+（本机验证于 10.0.400），以及一个装好 BepInEx 的游戏目录
（本补丁的引用全部来自游戏自己的 `BepInEx\core` 和 `BepInEx\interop`）。

```powershell
dotnet build -c Release -p:BepInExDir="C:\mnms_td_r18"
```

产物会自动复制到 `<BepInExDir>\BepInEx\plugins\MMTDPerfPatch\`。
默认 `BepInExDir` 是 `C:\mnms_td_r18`，换机器时用 `-p:BepInExDir=` 覆盖。

输出是确定性的：同一份源码编译两次字节相同（`Deterministic=true`，无 PDB）。

---

## 配置

首次启动生成 `BepInEx\config\MMTD.PerfPatch.cfg`，默认值即推荐值：

```ini
[Budget]
ProcessBudget = true
MaxProcessPerFrame = 6          # 4=最顺但译文出得慢，6=平衡，10=快但会顿一下，0=关闭限制
MaxBatchMilliseconds = 20

[Scan]
TrackedScan = true
TrackedBatchSize = 96
TrackedIntervalFrames = 3

[Throttle]
UnderlaySync = true
UnderlayIntervalFrames = 3      # 1 = 关闭节流（退回每帧）
```

---

## 验证

`BepInEx\LogOutput.log` 里应出现：

```
[Info   :MonsterMusumeTDMod Perf Patch] PerfPatch 2.0.0 已载入……
[Info   :MonsterMusumeTDMod Perf Patch] PerfPatch 2.0.0 安装完成，命中 2 个调度补丁点
```

第二行是「命中 2 个」就表示两条调度补丁都挂上了。如果日志写「未找到预期类型」，
说明主插件的内部方法名变了，补丁自动放弃，此时行为与没装补丁完全一致。

---

## 回滚

删掉 `BepInEx\plugins\MMTDPerfPatch\` 整个目录即可，不留任何痕迹。

---

## 已知边界

- 补丁依赖主插件的**内部命名**（方法名、字段名）。主插件大版本更新后可能失配，
  失配时安全降级，不会崩游戏，但也就不生效了 —— 需要跟着更新反射路径。
- 它只把「一帧干完」摊成「几帧干完」。单条文本 5 ms 的成本本身没有降低；
  要再快得从 `UiStyleManager.ApplyCore` 的规则匹配缓存和材质共享下手。
