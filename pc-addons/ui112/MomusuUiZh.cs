#if !CHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

[BepInPlugin("local.momusu.ui.zh", "Momusu Chinese UI Images", "1.1.2")]
public sealed class MomusuUiZh : BasePlugin
{
    private static readonly Dictionary<string, Sprite> Localized = new(StringComparer.Ordinal);
    private static readonly string[] Names = {
        "Footer_ImageHome", "Footer_ImageOrganization", "Footer_ImageNurturing",
        "Footer_ImageAdventure", "Footer_ImageGacha", "Footer_ImageShop", "Footer_ImageMission",
        "Quest_BtnTopMainOff", "Quest_BtnTopSubstoryOff", "Quest_BtnTopTrainingOff",
        "Quest_BtnTopDungeontOff", "Quest_BtnTopBossOff", "Quest_BtnTopSecretOff", "Quest_BtnTopLabyrinthOff"
    };
    private const string OverlayName = "__MomusuUiZhTitle";
    private static bool applying;
    private static readonly HashSet<string> Reported = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Warnings = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, byte[]> Png = new(StringComparer.Ordinal);
    private static readonly HashSet<int> PendingCheck = new();
    private const string Prefix = "__zh_";
    private static readonly HashSet<int> CardImages = new();
    private static BepInEx.Logging.ManualLogSource logger;

    // Top-left pixel coordinates in the 1131x1391 art sheet and in Unity's
    // untrimmed logical sprite rect. Artwork outside the title stays original.
    private readonly struct Layer
    {
        public readonly int X, Y, W, H, Left, Top, Width, Height, CanvasW, CanvasH;
        public Layer(int x,int y,int w,int h,int l,int t,int width,int height,int cw,int ch)
        { X=x; Y=y; W=w; H=h; Left=l; Top=t; Width=width; Height=height; CanvasW=cw; CanvasH=ch; }
    }
    private static readonly Dictionary<string, Layer> Titles = new(StringComparer.Ordinal) {
        ["Quest_BtnTopMainOff"]      = new Layer( 39, 458,459,145,  39,289,282,77,352,396),
        ["Quest_BtnTopSubstoryOff"]  = new Layer(595, 469,472,136,  26,312,279,77,332,420),
        ["Quest_BtnTopTrainingOff"]  = new Layer(183, 792,322,183, 143, 86,170,98,336,220),
        ["Quest_BtnTopDungeontOff"]  = new Layer(761, 786,285,191, 120, 85,198,101,336,220),
        ["Quest_BtnTopBossOff"]      = new Layer( 22,1245,305,103,  26,136,182,53,228,224),
        ["Quest_BtnTopSecretOff"]    = new Layer(410,1218,275,146,  22,117,190,87,228,224),
        ["Quest_BtnTopLabyrinthOff"] = new Layer(758,1247,332,101,  27,136,180,55,228,224),
        ["Battle_BtnAutoSkillOn"]=new Layer(0,0,0,0,0,0,112,120,112,120),
["Battle_BtnAutoSkillOff"]=new Layer(0,0,0,0,0,0,112,120,112,120),
["Common_BtnSquareOff"]=new Layer(0,0,0,0,92,27,176,48,296,104),
["Common_FontImageSortie"]=new Layer(0,0,0,0,114,30,130,73,244,132),
["Common_FontImageSortie1"]=new Layer(0,0,0,0,138,67,100,54,264,132),
["Common_FontImageSortie2"]=new Layer(0,0,0,0,142,68,98,53,264,132),
["Common_FontImageSortie3"]=new Layer(0,0,0,0,142,68,98,53,264,132),
["Header_BtnFriendOff"]=new Layer(0,0,0,0,16,117,128,44,164,172),
["Header_BtnStoryOff"]=new Layer(0,0,0,0,42,117,76,43,160,172),
["HomeRanch"]=new Layer(0,0,0,0,70,115,81,43,197,166),
["Quest_BtnTopTempleTowerOff"]=new Layer(0,0,0,0,260,216,218,67,512,320),
["Home_BtnMenuOff"]=new Layer(0,0,0,0,0,0,140,100,140,100),
["Home_BtnPresentOff"]=new Layer(0,0,0,0,0,0,109,100,109,100),
["Home_BtnNoticeOff"]=new Layer(0,0,0,0,0,0,101,100,101,100),
["Home_BtnBattleLogOff"]=new Layer(0,0,0,0,0,0,123,100,123,100),
["Common_FontImageReceived"]=new Layer(0,0,0,0,0,0,156,52,156,52),
["Story_ImageContentCostumeLabel"]=new Layer(0,0,0,0,0,0,131,24,131,24),
["Quest_FontImageDelegation"]=new Layer(0,0,0,0,0,0,170,40,170,40),
["RibbonA"] = new Layer(578,29,103,69, 15,34,85,31,332,420),
        ["RibbonB"] = new Layer(681,21,126,70,15,65,85,32,332,420)
    };
    private static byte[] sheetData;
    private static Texture2D atlas;
    private static Sprite AtlasSprite(string name)
    {
        if (atlas == null)
        {
            atlas = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(atlas, sheetData, true) || atlas.width != 1131 || atlas.height != 1391)
            {
                Object.Destroy(atlas);
                atlas = null;
                throw new InvalidDataException("Unexpected quest title atlas");
            }
            atlas.hideFlags = HideFlags.HideAndDontSave;
            atlas.wrapMode = TextureWrapMode.Clamp;
            atlas.name = "__zh_QuestTitles";
        }
        if (Localized.TryGetValue(name, out var cached) && cached != null && cached.texture == atlas)
            return cached;
        if(Slots.ContainsKey(name))return Section(name);
        var r = Titles[name];
        var s = Sprite.Create(atlas, new Rect(r.X, atlas.height-r.Y-r.H, r.W, r.H),
            new Vector2(0.5f,0.5f), 100f, 0, SpriteMeshType.FullRect);
        s.hideFlags = HideFlags.HideAndDontSave;
        s.name = Prefix + name;
        Localized[name] = s;
        return s;
    }

    private static Image Place(Image owner, string layerName, string key)
    {
        var tr = owner.transform.Find(layerName);
        Image ui;
        if (tr == null)
        {
            var child = new GameObject(layerName, Il2CppInterop.Runtime.Il2CppType.Of<RectTransform>());
            child.transform.SetParent(owner.transform, false);
            ui = child.AddComponent<Image>();
            ui.raycastTarget = false;
            ui.preserveAspect = false;
        }
        else ui = tr.GetComponent<Image>();
        var replacement = Titles[key].W == 0 ? Resolve(key) : AtlasSprite(key);
        if (ui.sprite != replacement)
        {
            var r = Titles[key];
            var rt = ui.rectTransform;
            rt.anchorMin = new Vector2((float)r.Left/r.CanvasW, 1f-(float)(r.Top+r.Height)/r.CanvasH);
            rt.anchorMax = new Vector2((float)(r.Left+r.Width)/r.CanvasW, 1f-(float)r.Top/r.CanvasH);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            ui.sprite = replacement;
        }
        if (!ui.gameObject.activeSelf) ui.gameObject.SetActive(true);
        return ui;
    }

    private static void Hide(Image owner, string layerName)
    {
        var tr = owner.transform.Find(layerName);
        if (tr != null && tr.gameObject.activeSelf) tr.gameObject.SetActive(false);
    }

    public override void Load()
    {
        logger = Log;
        var directory = Path.Combine(Paths.PluginPath, "MomusuUiZh", "Images");
        foreach(var item in Titles) if(item.Value.W==0) {
            using var source=typeof(MomusuUiZh).Assembly.GetManifestResourceStream("MomusuUiZh."+(item.Key.StartsWith("Battle_BtnAutoSkill",StringComparison.Ordinal)?"AutoPair":item.Key)+".png");
            if(source==null) continue;
            using var buf=new MemoryStream(); source.CopyTo(buf); Png[item.Key]=buf.ToArray();
        }
        var art = Path.Combine(directory, "QuestTitles.png");
        if (File.Exists(art)) sheetData = File.ReadAllBytes(art);
        foreach (var name in Names)
        {
            if (Titles.ContainsKey(name)) continue;
            var path = Path.Combine(directory, name + ".png");
            if (!File.Exists(path)) continue;
            // Keep managed data, not unprotected Unity objects, across the loading screen.
            Png[name] = File.ReadAllBytes(path);
        }
        var harmony = new Harmony("local.momusu.ui.zh");
        Costumes.Install(harmony, s=>Log.LogInfo(s)); var after = new HarmonyMethod(typeof(MomusuUiZh), nameof(Refresh));
        foreach (var target in new[] {
            AccessTools.PropertySetter(typeof(Image), nameof(Image.sprite)),
            AccessTools.PropertySetter(typeof(Image), nameof(Image.overrideSprite)),
            AccessTools.DeclaredMethod(typeof(Image), "OnEnable")
        })
        {
            if (target == null) continue;
            try { harmony.Patch(target, postfix: after); }
            catch (Exception ex) { Log.LogWarning($"{target.Name}: {ex.Message}"); }
        }
        AddComponent<MomusuUiImageDiscovery>();
        Log.LogInfo($"Footers={Png.Count}; quest atlas ready={sheetData != null}");
    }

    static readonly Dictionary<string,(string file,int y,int h)> Slots=new(){
      ["Unitlist_BtnSortOn"]=("FilterCN",100,242),["Unitlist_BtnSortOff"]=("FilterCN",384,242),
      ["Shop_FontImageExclusive"]=("ShopCN",63,376),["Shop_FontImageStonePurchase"]=("ShopCN",502,388),
      ["Shop_FontImageExchange"]=("ShopCN",936,380),["Shop_FontImageGacha"]=("ShopCN",1366,382),
      ["Shop_FontImageItemsale"]=("ShopCN",1840,240)
    };
    static readonly Dictionary<string,Texture2D> Sheets=new();
    static Sprite Section(string name){
      var s=Slots[name];
      if(!Sheets.TryGetValue(s.file,out var tex)||tex==null){
        tex=new Texture2D(2,2,TextureFormat.RGBA32,false);
        using var src=typeof(MomusuUiZh).Assembly.GetManifestResourceStream("MomusuUiZh."+s.file+".png");
        using var buf=new MemoryStream();src.CopyTo(buf);
        if(!ImageConversion.LoadImage(tex,buf.ToArray(),true))throw new InvalidDataException(s.file);
        tex.hideFlags=HideFlags.HideAndDontSave;Sheets[s.file]=tex;
      }
      var sp=Sprite.Create(tex,new Rect(0,tex.height-s.y-s.h,tex.width,s.h),new Vector2(.5f,.5f),100f,0,SpriteMeshType.FullRect);
      sp.name=Prefix+name;sp.hideFlags=HideFlags.HideAndDontSave;Localized[name]=sp;return sp;
    }
    private static Sprite Resolve(string name)
    {
        if (Localized.TryGetValue(name, out var cached) && cached != null && cached.texture != null)
            return cached;
        if(Slots.ContainsKey(name))return Section(name);
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(tex, Png[name], name!="Home_BtnMenuOff"))
        {
            Object.Destroy(tex);
            throw new InvalidDataException("Cannot decode " + name);
        }
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.hideFlags = HideFlags.HideAndDontSave;
        tex.name = Prefix + name + "_texture";
        if(name=="Home_BtnMenuOff"){
            try{
                int w=tex.width,h=tex.height;
                Color32[] pixels=tex.GetPixels32();
                var slate=new Color32(66,84,102,255);
                for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                    float dx=Math.Min(0,x-.35f*w)/(.342f*w),dy=(y-.5f*h)/(.468f*h);
                    if(dx*dx+dy*dy<1f && pixels[y*w+x].a<245)pixels[y*w+x]=slate;
                }
                tex.SetPixels32(pixels);tex.Apply(false,true);
            }catch(Exception e){logger?.LogWarning(e.Message);}
        }
        var sprite = Sprite.Create(tex, name.StartsWith("Battle_BtnAutoSkill",StringComparison.Ordinal) ? new Rect(name=="Battle_BtnAutoSkillOn"?0:tex.width/2,0,tex.width/2,tex.height) : name=="Story_ImageContentCostumeLabel" ? new Rect(0,tex.height*0.22f,tex.width,tex.height*0.56f) : new Rect(0, 0, tex.width, tex.height),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        sprite.hideFlags = HideFlags.HideAndDontSave;
        sprite.name = Prefix + name;
        Localized[name] = sprite;
        return sprite;
    }

    public static void Refresh(Image __instance) => ApplyImage(__instance, false);

    public static void ApplyImage(Image image, bool verify)
    {
        if (applying || image == null) return;
        try
        {
            applying = true;
            var original = image.overrideSprite;
            if (original == null || !original.name.StartsWith("Battle_BtnAutoSkill", StringComparison.Ordinal)) original = image.sprite;
            if (original == null) original = image.overrideSprite;
            if (original == null) return;
            var name = original.name;
            if (string.IsNullOrEmpty(name)) return;
            if (name.StartsWith(Prefix, StringComparison.Ordinal))
            {
                name = name.Substring(Prefix.Length);
                if (!name.StartsWith("Footer_", StringComparison.Ordinal)) return;
            }
            const string cloneSuffix = "(Clone)";
            if (name.EndsWith(cloneSuffix, StringComparison.Ordinal))
                name = name.Substring(0, name.Length - cloneSuffix.Length).TrimEnd();
            var match = Slots.ContainsKey(name) || Png.ContainsKey(name) || (sheetData != null && Titles.ContainsKey(name) && Titles[name].W!=0 && name.StartsWith("Quest_", StringComparison.Ordinal));
            var id = image.GetInstanceID();
            if (!match && !CardImages.Contains(id)) return;

            if(match && name.StartsWith("Battle_BtnAutoSkill",StringComparison.Ordinal)){
                var icon=Resolve(name);
                if(image.sprite==original){image.overrideSprite=null;image.sprite=icon;}
                else image.overrideSprite=icon;
                image.SetAllDirty();
                return;
            }
            if (match && (name=="Home_BtnMenuOff" || Slots.ContainsKey(name) || name.StartsWith("Footer_", StringComparison.Ordinal) || name=="HomeRanch" || name=="Header_BtnFriendOff" || name=="Quest_FontImageDelegation" || name=="Common_FontImageReceived" || name=="Home_BtnPresentOff" || name=="Home_BtnNoticeOff" || name=="Home_BtnBattleLogOff" || name=="Common_BtnSquareOff" || name=="Common_FontImageSortie" || name=="Story_ImageContentCostumeLabel"))
            {
                var localized = Resolve(name);
                var texture = localized.texture;
                bool current = image.sprite == localized && image.overrideSprite == localized &&
                               image.mainTexture == texture;
                if (current)
                {
                    if (verify && PendingCheck.Remove(id) && Reported.Add(name))
                        logger?.LogInfo($"Verified footer {name}: sprite={localized.name} texture={image.mainTexture.name} size={texture.width}x{texture.height}");
                    return;
                }
                if (verify && PendingCheck.Contains(id) && Warnings.Add(name))
                    logger?.LogWarning($"Footer reset on next scan: {name}, texture={image.mainTexture?.name}");
                // Replace the base sprite, not just Selectable's temporary override.
                image.overrideSprite = null;
                image.sprite = localized;
                if (image.overrideSprite != localized) image.overrideSprite = localized;
                image.SetAllDirty();
                PendingCheck.Add(id);
                return;
            }
            bool substory = name == "Quest_BtnTopSubstoryOff";
            if (!substory && CardImages.Contains(id))
            {
                Hide(image, OverlayName + "_A");
                Hide(image, OverlayName + "_B");
            }
            if (!match)
            {
                Hide(image, OverlayName);
                CardImages.Remove(id);
                return;
            }
            var layer = Place(image, OverlayName, name);
            CardImages.Add(id);
            if (substory)
            {
                Place(image, OverlayName + "_A", "RibbonA");
                Place(image, OverlayName + "_B", "RibbonB");
            }
            if (Titles[name].W==0) layer.color=image.color;
            if (verify && layer.mainTexture == layer.sprite.texture && Reported.Add(name))
                logger?.LogInfo("Verified painted title: " + name);
        }
        catch (Exception ex) { if (Warnings.Add(ex.Message)) logger?.LogWarning("Artwork swap skipped: " + ex.Message); }
        finally { applying = false; }
    }
}
public sealed class MomusuUiImageDiscovery : MonoBehaviour
{
    private float _nextScan;
    private Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<Image> _snapshot;
    private int _cursor;

    public MomusuUiImageDiscovery(IntPtr pointer) : base(pointer) { }

    public void Update()
    {
        if (_snapshot == null)
        {
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + 3f;
            _snapshot = Object.FindObjectsOfType<Image>();
            _cursor = 0;
        }
        // Bound per-frame Unity calls when a menu loads its sprite via serialization.
        var end = Math.Min(_cursor + 48, _snapshot.Length);
        while (_cursor < end)
            MomusuUiZh.ApplyImage(_snapshot[_cursor++], true);
        if (_cursor >= _snapshot.Length) _snapshot = null;
    }
}


#endif






