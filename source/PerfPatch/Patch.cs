using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MMTD.PerfPatch
{
    /// <summary>
    /// MMTD.PerfPatch v2.0 —— 只做调度，不碰翻译。
    /// v1.1 的做法（ProcessText 预算 + 反射重排队）会产生每帧几百次的重排队风暴，已废弃。
    /// v2.0 直接以预算版替换 RefreshPendingTexts / RefreshTrackedUnitDetailTexts 两个调度方法：
    ///   - 每帧最多处理 N 个文本，批量耗时超过 MaxBatchMilliseconds 立即收工；
    ///   - 未处理的条目留在原队列/原字典里，下一轮自然继续，零重排队；
    ///   - ProcessText / GetHierarchyPath / 一切翻译与样式代码完全不补丁，与官方 0.1.132 行为一致。
    /// 另保留 SyncAllUnderlayLayers 的帧间隔节流（描边副本全量同步从每帧改为每 3 帧）。
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency("MonsterMusumeTDMod", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class PerfPatchPlugin : BasePlugin
    {
        public const string PluginGuid = "MMTD.PerfPatch";
        public const string PluginName = "MonsterMusumeTDMod Perf Patch";
        public const string PluginVersion = "2.0.0";

        internal static ManualLogSource Logx;

        internal static ConfigEntry<bool> EnablePendingBudget;
        internal static ConfigEntry<int> MaxProcessPerFrame;
        internal static ConfigEntry<int> MaxBatchMilliseconds;
        internal static ConfigEntry<bool> EnableTrackedScan;
        internal static ConfigEntry<int> TrackedBatchSize;
        internal static ConfigEntry<int> TrackedIntervalFrames;
        internal static ConfigEntry<bool> EnableUnderlayThrottle;
        internal static ConfigEntry<int> UnderlayIntervalFrames;

        public override void Load()
        {
            Logx = Log;

            EnablePendingBudget = Config.Bind("Budget", "ProcessBudget", true,
                "用预算版替换 RefreshPendingTexts：每帧最多处理 MaxProcessPerFrame 个待处理文本，批量超过 MaxBatchMilliseconds 毫秒立即停止，剩余条目原样留在队列里下一帧继续。这是消除详情页秒级冻结的关键开关。");
            MaxProcessPerFrame = Config.Bind("Budget", "MaxProcessPerFrame", 6,
                "每帧最多处理多少个文本。越大恢复越快但越卡：4=最顺、6=平衡、10=快但会顿、0=关闭限制（等于原版一帧全干）。");
            MaxBatchMilliseconds = Config.Bind("Budget", "MaxBatchMilliseconds", 20,
                "单帧批量处理的毫秒上限，超过立即收工，防止个别重文本拖垮整帧。");
            EnableTrackedScan = Config.Bind("Scan", "TrackedScan", true,
                "用分批版替换 RefreshTrackedUnitDetailTexts：角色详情页跟踪文本改为每 TrackedIntervalFrames 帧扫描 TrackedBatchSize 个，而不是每次全量。");
            TrackedBatchSize = Config.Bind("Scan", "TrackedBatchSize", 96,
                "详情页跟踪文本每轮最多检查多少个（处理仍受每帧预算约束）。");
            TrackedIntervalFrames = Config.Bind("Scan", "TrackedIntervalFrames", 3,
                "详情页跟踪文本的扫描间隔帧数。");
            EnableUnderlayThrottle = Config.Bind("Throttle", "UnderlaySync", true,
                "节流 UiStyleManager.SyncAllUnderlayLayers（每帧对所有描边副本做全量属性同步）。true = 从每帧改为每 N 帧。");
            UnderlayIntervalFrames = Config.Bind("Throttle", "UnderlayIntervalFrames", 3,
                "UnderlaySync 的间隔帧数。1 = 关闭节流（每帧）。2~4 视觉几乎无感。");

            AddComponent<BootstrapBehaviour>();
            Logx.LogInfo("PerfPatch 2.0.0 已载入，等待 MonsterMusumeTDMod 就绪后安装调度补丁。");
        }
    }

    public sealed class BootstrapBehaviour : MonoBehaviour
    {
        private float _nextTry;
        private int _tries;
        private bool _done;

        public BootstrapBehaviour(IntPtr ptr) : base(ptr) { }

        public void Update()
        {
            if (_done)
            {
                return;
            }
            float now = Time.unscaledTime;
            if (now < _nextTry)
            {
                return;
            }
            _nextTry = now + 0.5f;
            _tries++;
            if (_tries > 120)
            {
                _done = true;
                PerfPatchPlugin.Logx.LogWarning("等不到 MonsterMusumeTDMod，放弃安装补丁。");
                return;
            }
            try
            {
                if (Patcher.TryInstall(out string report))
                {
                    _done = true;
                    PerfPatchPlugin.Logx.LogInfo(report);
                }
            }
            catch (Exception ex)
            {
                PerfPatchPlugin.Logx.LogWarning("安装补丁时出错: " + ex);
            }
        }
    }

    internal static class Patcher
    {
        private static Harmony _harmony;
        private static bool _installed;
        private static bool _failed;

        internal static bool TryInstall(out string report)
        {
            report = null;
            if (_installed)
            {
                report = "补丁已安装。";
                return true;
            }
            if (_failed)
            {
                return false;
            }

            Assembly modAssembly = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (asm.GetName().Name == "MonsterMusumeTDMod")
                {
                    modAssembly = asm;
                    break;
                }
            }
            if (modAssembly == null)
            {
                return false;
            }

            Type scanner = modAssembly.GetType("MonsterMusumeTDMod.Patches.UiCanvasTranslationScanner");
            Type tmpFont = modAssembly.GetType("MonsterMusumeTDMod.Services.TmpFontInstaller");
            Type styleMgr = modAssembly.GetType("MonsterMusumeTDMod.Services.UiStyleManager");
            Type queueTypeDef = modAssembly.GetType("MonsterMusumeTDMod.Services.UiRefreshQueue`1");
            if (scanner == null || tmpFont == null || styleMgr == null || queueTypeDef == null)
            {
                _failed = true;
                report = "未在 MonsterMusumeTDMod 中找到预期类型，v2.0 补丁不安装（保持原版行为）。";
                PerfPatchPlugin.Logx.LogWarning(report);
                return true;
            }

            try
            {
                if (!PerfState.Prepare(scanner, tmpFont, styleMgr, queueTypeDef))
                {
                    _failed = true;
                    report = "反射初始化失败，v2.0 补丁不安装（保持原版行为）。";
                    PerfPatchPlugin.Logx.LogWarning(report);
                    return true;
                }
            }
            catch (Exception ex)
            {
                _failed = true;
                report = "反射初始化异常: " + ex.Message;
                PerfPatchPlugin.Logx.LogWarning(report);
                return true;
            }

            _harmony = new Harmony(PerfPatchPlugin.PluginGuid);
            int patched = 0;

            MethodInfo refreshPending = scanner.GetMethod("RefreshPendingTexts",
                BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
            if (refreshPending != null && PerfPatchPlugin.EnablePendingBudget.Value)
            {
                _harmony.Patch(refreshPending, new HarmonyMethod(typeof(Patches).GetMethod(nameof(Patches.RefreshPendingTexts_Prefix))));
                patched++;
            }

            MethodInfo refreshTracked = scanner.GetMethod("RefreshTrackedUnitDetailTexts",
                BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
            if (refreshTracked != null && PerfPatchPlugin.EnableTrackedScan.Value)
            {
                _harmony.Patch(refreshTracked, new HarmonyMethod(typeof(Patches).GetMethod(nameof(Patches.RefreshTrackedUnitDetailTexts_Prefix))));
                patched++;
            }

            if (PerfPatchPlugin.EnableUnderlayThrottle.Value)
            {
                MethodInfo syncAll = styleMgr.GetMethod("SyncAllUnderlayLayers",
                    BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (syncAll != null)
                {
                    _harmony.Patch(syncAll, new HarmonyMethod(typeof(Patches).GetMethod(nameof(Patches.SyncAllUnderlayLayers_Prefix))));
                    patched++;
                }
            }

            _installed = true;
            report = "PerfPatch 2.0.0 安装完成，命中 " + patched + " 个调度补丁点（翻译路径未做任何改动）。";
            return true;
        }
    }

    /// <summary>缓存的反射句柄 + 预算调度逻辑。</summary>
    internal static class PerfState
    {
        private static FieldInfo _fiPendingQueue;
        private static FieldInfo _fiQueueEntries;
        private static FieldInfo _fiUnitDetailTexts;
        private static FieldInfo _fiUnitDetailSnapshot;
        private static PropertyInfo _piEntryText;
        private static PropertyInfo _piEntryReadyFrame;
        private static MethodInfo _miQueueRemove;
        private static MethodInfo _miProcessText;
        private static MethodInfo _miRecordState;
        private static MethodInfo _miIsStateCurrent;
        private static MethodInfo _miIsUnderUiCanvas;
        private static MethodInfo _miIsSoftOutline;
        private static MethodInfo _miIsUnitDetail;

        internal static bool Ready { get; private set; }

        private static int _budgetFrame = -1;
        private static int _budgetUsed;
        private static int _trackedCursor;

        private static readonly List<int> ReadyIds = new List<int>(16);
        private static readonly List<TMP_Text> ReadyTexts = new List<TMP_Text>(16);

        internal static bool Prepare(Type scanner, Type tmpFont, Type styleMgr, Type queueTypeDef)
        {
            Type queueType = queueTypeDef.MakeGenericType(typeof(TMP_Text));
            Type entryType = queueType.GetNestedType("Entry", BindingFlags.NonPublic);
            if (entryType == null)
            {
                return false;
            }
            _fiPendingQueue = scanner.GetField("PendingTextRefreshes", BindingFlags.NonPublic | BindingFlags.Static);
            _fiQueueEntries = queueType.GetField("_entries", BindingFlags.NonPublic | BindingFlags.Instance);
            _fiUnitDetailTexts = scanner.GetField("_unitDetailTexts", BindingFlags.NonPublic | BindingFlags.Instance);
            _fiUnitDetailSnapshot = scanner.GetField("_unitDetailTextSnapshot", BindingFlags.NonPublic | BindingFlags.Instance);
            _piEntryText = entryType.GetProperty("Text", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            _piEntryReadyFrame = entryType.GetProperty("ReadyFrame", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            _miQueueRemove = queueType.GetMethod("Remove", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(int) }, null);
            _miProcessText = scanner.GetMethod("ProcessText", BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(TMP_Text), typeof(bool), typeof(bool) }, null);
            _miRecordState = scanner.GetMethod("RecordProcessingState", BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(TMP_Text) }, null);
            _miIsStateCurrent = scanner.GetMethod("IsProcessingStateCurrent", BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(TMP_Text), typeof(int) }, null);
            _miIsUnderUiCanvas = tmpFont.GetMethod("IsUnderUiCanvas", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(object) }, null);
            _miIsSoftOutline = tmpFont.GetMethod("IsUiTextSoftOutlineLayer", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(object) }, null);
            _miIsUnitDetail = tmpFont.GetMethod("IsUnitDetailFontOverride", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(object) }, null);
            if (_fiPendingQueue == null || _fiQueueEntries == null || _fiUnitDetailTexts == null || _fiUnitDetailSnapshot == null ||
                _piEntryText == null || _piEntryReadyFrame == null || _miQueueRemove == null || _miProcessText == null ||
                _miRecordState == null || _miIsStateCurrent == null || _miIsUnderUiCanvas == null || _miIsSoftOutline == null || _miIsUnitDetail == null)
            {
                return false;
            }
            Ready = true;
            return true;
        }

        internal static int RemainingBudget()
        {
            int frame = Time.frameCount;
            if (frame != _budgetFrame)
            {
                _budgetFrame = frame;
                _budgetUsed = 0;
            }
            int max = PerfPatchPlugin.MaxProcessPerFrame.Value;
            return max <= 0 ? int.MaxValue : (max - _budgetUsed);
        }

        private static bool IsUsableText(TMP_Text item)
        {
            if ((object)item == null || (Object)(object)item == (Object)null)
            {
                return false;
            }
            GameObject go = ((Component)item).gameObject;
            if ((Object)(object)go == (Object)null || !go.activeInHierarchy)
            {
                return false;
            }
            if (!(bool)_miIsUnderUiCanvas.Invoke(null, new object[] { item }))
            {
                return false;
            }
            return !(bool)_miIsSoftOutline.Invoke(null, new object[] { item });
        }

        // 预算版 RefreshPendingTexts：
        // 只从待处理队列里取预算内的就绪条目，逐个校验并处理；
        // 处理不完的留在队列里下一帧继续，杜绝原版“整队弹出、单帧全干”的冻结。
        internal static void RunPending(object scanner)
        {
            object queue = _fiPendingQueue.GetValue(null);
            if (queue == null)
            {
                return;
            }
            IDictionary entries = _fiQueueEntries.GetValue(queue) as IDictionary;
            if (entries == null || entries.Count == 0)
            {
                return;
            }
            int budget = RemainingBudget();
            if (budget <= 0)
            {
                return;
            }
            int frame = Time.frameCount;
            ReadyIds.Clear();
            ReadyTexts.Clear();
            foreach (DictionaryEntry de in entries)
            {
                object entry = de.Value;
                if (entry == null)
                {
                    continue;
                }
                int readyFrame = (int)_piEntryReadyFrame.GetValue(entry);
                if (readyFrame <= frame)
                {
                    ReadyIds.Add((int)de.Key);
                    ReadyTexts.Add((TMP_Text)_piEntryText.GetValue(entry));
                    if (ReadyIds.Count >= budget)
                    {
                        break;
                    }
                }
            }
            if (ReadyIds.Count == 0)
            {
                return;
            }
            long start = Stopwatch.GetTimestamp();
            double capMs = PerfPatchPlugin.MaxBatchMilliseconds.Value;
            for (int i = 0; i < ReadyIds.Count; i++)
            {
                TMP_Text item = ReadyTexts[i];
                int id = ReadyIds[i];
                if (!IsUsableText(item))
                {
                    _miQueueRemove.Invoke(queue, new object[] { id });
                    continue;
                }
                _miProcessText.Invoke(scanner, new object[] { item, false, true });
                _miRecordState.Invoke(scanner, new object[] { item });
                _miQueueRemove.Invoke(queue, new object[] { id });
                _budgetUsed++;
                double elapsed = (double)(Stopwatch.GetTimestamp() - start) * 1000.0 / (double)Stopwatch.Frequency;
                if (elapsed >= capMs || RemainingBudget() <= 0)
                {
                    break;
                }
            }
        }

        // 分批版 RefreshTrackedUnitDetailTexts：
        // 每 TrackedIntervalFrames 帧从旋转游标处最多检查 TrackedBatchSize 个跟踪文本，
        // 过期的按预算处理，处理不完的留在字典里下一轮接着来。
        internal static void RunTracked(object scanner)
        {
            int interval = PerfPatchPlugin.TrackedIntervalFrames.Value;
            if (interval > 1 && Time.frameCount % interval != 0)
            {
                return;
            }
            IDictionary dict = _fiUnitDetailTexts.GetValue(scanner) as IDictionary;
            if (dict == null || dict.Count == 0)
            {
                _trackedCursor = 0;
                return;
            }
            if (RemainingBudget() <= 0)
            {
                return;
            }
            IList snapshot = _fiUnitDetailSnapshot.GetValue(scanner) as IList;
            if (snapshot == null)
            {
                return;
            }
            snapshot.Clear();
            foreach (DictionaryEntry de in dict)
            {
                snapshot.Add(de.Value);
            }
            int count = snapshot.Count;
            if (_trackedCursor >= count)
            {
                _trackedCursor = 0;
            }
            int scanLimit = Math.Min(count, PerfPatchPlugin.TrackedBatchSize.Value);
            for (int i = 0; i < scanLimit && RemainingBudget() > 0; i++)
            {
                TMP_Text item = (TMP_Text)snapshot[_trackedCursor];
                _trackedCursor++;
                if (_trackedCursor >= count)
                {
                    _trackedCursor = 0;
                }
                if ((object)item == null || (Object)(object)item == (Object)null)
                {
                    continue;
                }
                GameObject go = ((Component)item).gameObject;
                if ((Object)(object)go == (Object)null || !go.activeInHierarchy)
                {
                    continue;
                }
                if (!(bool)_miIsUnitDetail.Invoke(null, new object[] { item }))
                {
                    continue;
                }
                int id = ((Object)(object)item).GetInstanceID();
                if (!(bool)_miIsStateCurrent.Invoke(scanner, new object[] { item, id }))
                {
                    _miProcessText.Invoke(scanner, new object[] { item, false, false });
                    _miRecordState.Invoke(scanner, new object[] { item });
                    _budgetUsed++;
                }
            }
        }
    }

    internal static class Patches
    {
        public static bool RefreshPendingTexts_Prefix(object __instance)
        {
            if (!PerfState.Ready)
            {
                return true;
            }
            try
            {
                PerfState.RunPending(__instance);
                return false;
            }
            catch
            {
                return true;
            }
        }

        public static bool RefreshTrackedUnitDetailTexts_Prefix(object __instance)
        {
            if (!PerfState.Ready)
            {
                return true;
            }
            try
            {
                PerfState.RunTracked(__instance);
                return false;
            }
            catch
            {
                return true;
            }
        }

        public static bool SyncAllUnderlayLayers_Prefix()
        {
            try
            {
                int interval = PerfPatchPlugin.UnderlayIntervalFrames.Value;
                if (interval <= 1)
                {
                    return true;
                }
                return (Time.frameCount % interval) == 0;
            }
            catch
            {
                return true;
            }
        }
    }
}
