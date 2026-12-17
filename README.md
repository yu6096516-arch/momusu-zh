# 魔物娘TD 完整汉化

《モンスター娘TD（魔物娘TDX）》PC 版中文汉化。

### [下载 PC 完整汉化 v2.1.4（2026-12-17 R4）](https://github.com/yu6096516-arch/momusu-zh/releases/tag/v2.1.4)

已整合 UI、图鉴语音字幕、战斗提示和签到修复，不用另装增补包。首次安装仍需下方前置。升级前请退出游戏、备份 BepInEx，旧版如装过 Mms60.dll，请移出插件目录。

---

## 前置依赖（必须先有）

发行包**只含插件 + 译文 + 字体 + 配置**，不含 BepInEx 核心。游戏根目录要先具备下面这套：

| 依赖 | 版本（实测可用） | 说明 |
|---|---|---|
| 游戏本体 | モンスター娘TDX PC / Unity **2022.3.62** IL2CPP x64 | 需要有 `GameAssembly.dll`、`monster_musume_tdx.exe` |
| BepInEx | **6.0.0-be.785（IL2CPP / win-x64）** | 含 `winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`BepInEx\core\*` |
| Unity Doorstop | **4.5.0** | 由 BepInEx 6 安装器一并放入；`doorstop_config.ini` 的 `target_assembly = BepInEx\core\BepInEx.Unity.IL2CPP.dll` |
| .NET 运行时 | **.NET 6（6.0.7）** | BepInEx 6 的 loader 需要；游戏目录 `dotnet\`（coreclr/System.*）或系统装的 .NET 6 均可 |
| Unity 托管库 | `BepInEx\unity-libs`（2022.3.62） | 第一次启动时 Il2CppInterop 用它生成 `BepInEx\interop\`，会慢几分钟，属正常 |

**不用自己到处找**：整套前置已经打成压缩包，直接下：

> **前置包（38 MB）**：<https://github.com/yu6096516-arch/momusu-zh/releases/tag/prereq-6.0.0-be.785>
> 文件名：`BepInEx_6.0.0-be.785_IL2CPP_win-x64_prereq.zip`
> 解压到**游戏根目录**（和 `monster_musume_tdx.exe` 同一层），合并覆盖；先启动一次游戏，
> 等它生成 `BepInEx\interop\`（几十个 dll，几分钟），再装汉化包。

其余都不用装：字体（`alimama`）、薄码（`MonsterMusumeTDMod.dll` 内置 `[Mosaic] EnableSpineMosaicReplacement`）、译文、性能补丁全部随包。

> ⚠️ 发行包**不能单独用在裸游戏上**：包里只有 `BepInEx\config` 和 `BepInEx\plugins`，缺 `BepInEx\core` 会直接起不来。先装好 BepInEx 6 IL2CPP，再覆盖发行包。

---

## 怎么装（顺序别反：先前置，再汉化包）

**第一步：装前置**

到 [前置 Release](https://github.com/yu6096516-arch/momusu-zh/releases/tag/prereq-6.0.0-be.785) 下
`BepInEx_6.0.0-be.785_IL2CPP_win-x64_prereq.zip`（38 MB），解压到游戏根目录；
启动一次游戏，等它生成 `BepInEx\interop\` 后退出。

**第二步：装汉化包**

到 [Releases](https://github.com/yu6096516-arch/momusu-zh/releases/tag/v2.1.4) 下载 MonmusuTD_PC_20261217_r4.zip，将其中的 BepInEx 文件夹合并到游戏根目录，重启游戏。升级时请注意保留个人配置。

---

## 怎么用

| 操作 | 效果 |
|---|---|
| 启动游戏 | 自动加载中文 |
| 按 **F6** | 手动重载/同步译文（改完文件不用重启） |
| 按 **F8** | 导出当前界面的文本快照（排查漏翻用） |

配置文件 `BepInEx\config\MonsterMusumeTDMod.cfg`：

```ini
[Translation]
Enabled = true

[Translation.Font]
FontAssetPath = alimama      # 中文用这套字体

[Translation.Update]
Enabled = false              # 自动更新：建议关，别让它覆盖本地
ManualSyncWithF6 = false     # F6 只重载本地
```

> PC 源码加入了 `FontAssetAutoUpdate`（默认 `false`）。即使旧配置还留有 `AssetBaseUrl`，译文同步也不会下载或安装字体。旧版 DLL 不识别此开关，仍需将 `AssetBaseUrl` 留空；若本地字体已被覆盖，还需从发行包恢复补字后的 `alimama`。

---

## 人物详细页不卡了（v2.0 起自带）

v2.0 的包里多了一个独立插件 `BepInEx\plugins\MMTDPerfPatch\MonsterMusumeTDMod.PerfPatch.dll`，
**装完即生效，不用配置**。

它治的是这个：原版把一次切页产生的几百条待翻译文本**在同一帧里全部处理完**，
单条约 5 ms，355 条就是 1.8 秒，画面冻住。补丁改成每帧最多 6 条、单帧最多 20 ms，
剩下的下一帧继续，翻译一条不丢。

确认它在跑，看 `BepInEx\LogOutput.log`：

```
[Info   :MonsterMusumeTDMod Perf Patch] PerfPatch 2.0.0 安装完成，命中 2 个调度补丁点
```

还是有点顿，改 `BepInEx\config\MMTD.PerfPatch.cfg`：

```ini
[Budget]
MaxProcessPerFrame = 4       # 越小越顺，译文出得越慢；4=最顺，6=平衡，10=快但会顿
MaxBatchMilliseconds = 15
```

不想用它：删掉 `BepInEx\plugins\MMTDPerfPatch\` 整个目录即可，主 DLL 一行没动过。

---

## 更新记录

**v2.1.4（R4）** — 修正贝拉加拉专武「巴塔·加拉」：在场时，我方所有单位施加冻结的成功率变为原来的1.2倍。仅修正译文，不改变战斗数值。

**v2.1.3（2026-12-17）** — [完整包与说明](https://github.com/yu6096516-arch/momusu-zh/releases/tag/v2.1.3)。新增 198 条主数据、20 个场景共 753 条台词，补齐签到和新角色语音匹配键，统一三名角色译名。未包含已撤回的 60 帧插件。

**v2.1（2026-12-10）** — 同步 12/10 更新（1.1.152 / 672064ec70）
- 主数据新增 92 条全部译完：护符系统（24 条）、第八回圣诞大讨伐（活动名/每日任务/讨伐说明/暗黑圣诞老人图鉴）、3 个扭蛋详情、商店礼包与页签、新敌人名
- 活动剧情 6 个场景 141 行人工翻译（Ev1119051/052/071/072、Eb111906A/B）
- 签到界面台词改由 `login_bonus_cell.speech_text` 提供、换行为 `\r\n`，已补两种写法
- 详细页觉醒皮肤名（`【蒼聖のシージャイアント娘】オルメア`）、种族多标签组合（`デミ,海魔` 等 27 种）
- 剧情名字牌：`names` 补 199 条（`ユラナ・ゾッタ` / `ユナラ・ゾッタ` 差一个假名导致一直显示原文）
- 插件 0.1.134：新增 Utage 屏幕空间马赛克抑制（`Utage/GrabPass/Mosaic`、`Utage/ImageEffect/Mosaic`），寝室 R18 场景内自动关闭、离开恢复
- 译文文件 4,442 个，manifest 重算

**v2.0（2026-12-05）** — 内置性能补丁，人物详细页不再卡
- 词表沿用 v1.7（317,058 条），一条没改
- 新增 `MMTDPerfPatch` 调度补丁：帧预算 / 分批扫描 / 描边节流
- 主插件 `MonsterMusumeTDMod.dll` 与 v1.6、v1.7 逐字节相同，官方更新可直接替换
- 补丁源码在 [`source/PerfPatch/`](source/PerfPatch/)

**v1.7（2026-12-05）** — 补 12/3 新角色漏翻
- 名字牌 / 技能名 / 特性名 / 解析后形态共 +97 条，词条 316,961 → 317,058
- `names` 12,962 → 12,968，`unit_names` 816 → 822，`_awaked` 4,403 → 4,468

**v1.6（2026-12-04）** — 译文全量重整

浏览器注入式汉化器（另一套方案，不改游戏文件）见 `browser-translator/`，
分发包与源码在 [Releases](https://github.com/yu6096516-arch/momusu-zh/releases/tag/v0.1.0)。

---

## 支持

如果这个汉化帮到你，可以在 **爱发电** 请我喝桶席尔娃牛奶：

<https://ifdian.net/a/mmstd>

---

## 鸣谢

- **极大理想环**：浏览器汉化提供者
- **Alks丶**：UI 汉化
- **浅海蜗牛**：主线汉化
- **肉包**：全角色、全皮肤、全插件魔物娘TD账号提供
- 插件与初始译文框架：[Berumic](https://github.com/Berumic)（`MomusuMod-Android-workflow`、`MonsterMusumeTDChineseTranslation`）——魔物娘安卓汉化提供
- 字体：Alimama 方圆体（重做图集以支持生僻字）
