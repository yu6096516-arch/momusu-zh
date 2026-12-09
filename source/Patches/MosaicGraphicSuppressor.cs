using System;
using System.Collections.Generic;
using MonsterMusumeTDMod.Core;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterMusumeTDMod.Patches;

/// <summary>
/// 寝室（_r18 剧情）里 Utage 的屏幕空间马赛克（Utage/GrabPass/Mosaic、Utage/ImageEffect/Mosaic）
/// 由 Graphic/Renderer 上的材质绘制，原来的 MosaicSuppressor 只处理 Spine 马赛克，覆盖不到。
/// 这里在 R18 场景里把这些使用马赛克着色器的图形暂时关掉，离开 R18 再恢复。
/// 开关沿用 [Mosaic] EnableSpineMosaicReplacement。
/// </summary>
public sealed class MosaicGraphicSuppressor : MonoBehaviour
{
    private const float ScanIntervalSeconds = 0.5f;

    private float _nextScanTime;
    private readonly Dictionary<int, Graphic> _disabledGraphics = new();
    private readonly Dictionary<int, Renderer> _disabledRenderers = new();
    private readonly HashSet<int> _alive = new();

    public MosaicGraphicSuppressor(IntPtr pointer)
        : base(pointer)
    {
    }

    public void Awake()
    {
        _nextScanTime = Time.unscaledTime + 1.5f;
    }

    public void Update()
    {
        if (Plugin.Settings == null || Time.unscaledTime < _nextScanTime)
            return;
        _nextScanTime = Time.unscaledTime + ScanIntervalSeconds;

        if (!Plugin.Settings.EnableSpineMosaicReplacement.Value ||
            !R18DialogueBackgroundController.IsR18SceneActive())
        {
            RestoreAll();
            return;
        }

        _alive.Clear();

        try
        {
            foreach (var graphic in Resources.FindObjectsOfTypeAll<Graphic>())
            {
                if (graphic == null)
                    continue;
                var id = graphic.GetInstanceID();
                if (_disabledGraphics.ContainsKey(id))
                {
                    _alive.Add(id);
                    continue;
                }
                if (!UsesMosaicShader(graphic.material))
                    continue;
                graphic.enabled = false;
                _disabledGraphics[id] = graphic;
                _alive.Add(id);
            }
        }
        catch (Exception exception)
        {
            Plugin.Log?.LogWarning($"MosaicGraphicSuppressor (graphic) failed: {exception.Message}");
        }

        try
        {
            foreach (var renderer in Resources.FindObjectsOfTypeAll<Renderer>())
            {
                if (renderer == null)
                    continue;
                var id = renderer.GetInstanceID();
                if (_disabledRenderers.ContainsKey(id))
                {
                    _alive.Add(id);
                    continue;
                }
                var materials = renderer.sharedMaterials;
                var mosaic = false;
                if (materials != null)
                {
                    foreach (var material in materials)
                    {
                        if (UsesMosaicShader(material))
                        {
                            mosaic = true;
                            break;
                        }
                    }
                }
                if (!mosaic)
                    continue;
                renderer.enabled = false;
                _disabledRenderers[id] = renderer;
                _alive.Add(id);
            }
        }
        catch (Exception exception)
        {
            Plugin.Log?.LogWarning($"MosaicGraphicSuppressor (renderer) failed: {exception.Message}");
        }

        PruneMissing();
    }

    private void PruneMissing()
    {
        List<int> stale = null;
        foreach (var id in _disabledGraphics.Keys)
        {
            if (_alive.Contains(id))
                continue;
            (stale ??= new List<int>()).Add(id);
        }
        if (stale != null)
            foreach (var id in stale)
                _disabledGraphics.Remove(id);

        stale = null;
        foreach (var id in _disabledRenderers.Keys)
        {
            if (_alive.Contains(id))
                continue;
            (stale ??= new List<int>()).Add(id);
        }
        if (stale != null)
            foreach (var id in stale)
                _disabledRenderers.Remove(id);
    }

    private void RestoreAll()
    {
        foreach (var pair in _disabledGraphics)
        {
            try
            {
                if (pair.Value != null)
                    pair.Value.enabled = true;
            }
            catch
            {
                // ignored
            }
        }
        _disabledGraphics.Clear();

        foreach (var pair in _disabledRenderers)
        {
            try
            {
                if (pair.Value != null)
                    pair.Value.enabled = true;
            }
            catch
            {
                // ignored
            }
        }
        _disabledRenderers.Clear();
    }

    private static bool UsesMosaicShader(Material material)
    {
        if (material == null)
            return false;
        var shader = material.shader;
        if (shader == null || string.IsNullOrEmpty(shader.name))
            return false;
        var name = shader.name;
        if (name.IndexOf("Mosaic", StringComparison.OrdinalIgnoreCase) < 0)
            return false;
        // 只处理屏幕空间马赛克；Spine 角色身上的马赛克由 MosaicSuppressor 负责
        return name.IndexOf("Utage", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("GrabPass", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("ImageEffect", StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
