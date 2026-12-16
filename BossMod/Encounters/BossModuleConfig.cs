using Dalamud.Interface;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BossMod;

[ConfigDisplay(Name = "BOSS模块和雷达", Order = 1)]
public sealed class BossModuleConfig : ConfigNode
{
    public bool RadarResize;

    public override void DrawCustom(UITree tree, WorldState ws)
    {
        if (UIMisc.M3Button("窗口居中"))
        {
            Service.BossModWindow?.RecenterWindow();
        }
    }

    [SectionStart("首领模块", icon: FontAwesomeIcon.PuzzlePiece)]
    // boss module settings
    [PropertyCombo(["占位（仅供开发）", "开发中", "已贡献", "已验证", "支持 AI"])]
    [PropertyDisplay("模块加载的最低完成度", tooltip: "部分模块带有\"WIP\"（开发中）状态，修改此设置可强制加载这些模块")]
    public BossModuleInfo.Maturity MinMaturity = BossModuleInfo.Maturity.Contributed;

    // Modules explicitly disabled from Supported fights. Primary actor OIDs are used as unique module IDs.
    public uint[] DisabledModuleOIDs = [];
    [JsonIgnore]
    internal HashSet<uint>? _disabledModuleOIDs;

    [PropertyDisplay("允许模块自动使用技能", tooltip: "例如：在击退发生前自动使用防击退技能")]
    public bool AllowAutomaticActions = true;

    [PropertyDisplay("在任务搜索器中标记已支持的任务", tooltip: "在已支持的普通及高难度任务等级要求旁显示“BMR”标记。\n颜色表示该任务可加载的首领模块中的最低完成度：红色 = 开发中，蓝色 = 已贡献，绿色 = 已验证，金色 = 支持 AI。")]
    public bool ShowDutyFinderIndicator = true;

    [PropertyDisplay("最大加载距离", tooltip: "仅加载此距离内的首领模块。非副本区域内，超出此距离也会卸载已加载的模块。低于 100 米的值按 100 米处理。", format: "%.0f 米")]
    [PropertySlider(100f, 500f, Speed = 0.1f, Logarithmic = true)]
    public float MaxLoadDistance = 500f;

    [SectionStart("雷达窗口", icon: FontAwesomeIcon.WindowMaximize)]
    // radar window settings
    [PropertyDisplay("启用雷达", separator: true)]
    public bool EnableRadar = true;

    [PropertyDisplay("[设置调整用]显示测试雷达和提示窗口", tooltip: "无需进入首领战即可配置雷达和提示窗口，便于调试", separator: true, depends: nameof(EnableRadar))]
    public bool ShowDemo = false;

    [PropertyDisplay("锁定雷达和提示窗口的位置及鼠标交互")]
    public bool Lock = false;

    [PropertyDisplay("透明雷达窗口背景", tooltip: "竞技场以外的点击会穿透窗口。拖动竞技场可移动雷达，右键点击可重新居中。锁定雷达后，所有点击都会穿透。透明效果仅在游戏所在显示器上有效。")]
    public bool TrishaMode = true;

    [PropertyDisplay("为雷达竞技场添加不透明背景")]
    public bool OpaqueArenaBackground = true;

    [PropertyDisplay("雷达竞技场缩放比例", tooltip: "雷达窗口中竞技场的显示比例", format: "%.2fx")]
    [PropertySlider(0.1f, 10f, Speed = 0.1f, Logarithmic = true)]
    public float ArenaScale = 1f;

    [PropertyDisplay("根据镜头方向旋转雷达")]
    public bool RotateArena = true;

    [PropertyDisplay("当禁用旋转时镜像翻转180°")]
    public bool FlipArena = false;

    [PropertyDisplay("为雷达旋转预留额外空间", tooltip: "开启旋转功能时，可为雷达两侧预留空间以防止边缘裁剪，适应战斗中的镜头旋转或方向标识需求", format: "%.2fx")]
    [PropertySlider(1f, 2f, Speed = 0.1f, Logarithmic = true)]
    public float SlackForRotations = 1.5f;

    [SectionStart("雷达内容", icon: FontAwesomeIcon.MapMarkedAlt)]
    [PropertyDisplay("显示雷达竞技场边框")]
    public bool ShowBorder = true;

    [PropertyDisplay("玩家处于危险区域时改变边框颜色", tooltip: "当你站在可能被机制击中的位置时，竞技场边框将使用敌人颜色。", depends: nameof(ShowBorder))]
    public bool ShowBorderRisk = true;

    [PropertyDisplay("显示雷达标记的轮廓和阴影")]
    public bool ShowOutlinesAndShadows = true;

    [PropertyDisplay("雷达元素厚度缩放因子", tooltip: "全局缩放雷达元素轮廓厚度", format: "%.2fx")]
    [PropertySlider(0.1f, 10f, Speed = 0.1f, Logarithmic = true)]
    public float ThicknessScale = 1f;

    [PropertyDisplay("角色三角标记缩放比例", format: "%.2fx")]
    [PropertySlider(0.1f, 10f, Speed = 0.1f)]
    public float ActorScale = 1f;

    [PropertyDisplay("在雷达上显示方位名称")]
    public bool ShowCardinals = false;

    [PropertyDisplay("方位名称字体大小", depends: nameof(ShowCardinals))]
    [PropertySlider(0.1f, 100f, Speed = 1f)]
    public float CardinalsFontSize = 17f;

    [PropertyDisplay("在雷达上显示标记")]
    public bool ShowWaymarks = false;

    [PropertyDisplay("标记字体大小", depends: nameof(ShowWaymarks))]
    [PropertySlider(0.1f, 100f, Speed = 1f)]
    public float WaymarkFontSize = 22f;

    [PropertyDisplay("在雷达上显示标记（'攻击'、'束缚'、'忽略'和形状标记）")]
    public bool ShowSigns = false;

    [PropertyDisplay("始终显示所有存活的队伍成员")]
    public bool ShowIrrelevantPlayers = false;

    [PropertyDisplay("为雷达中无默认颜色的玩家按职责显示颜色")]
    public bool ColorPlayersBasedOnRole = false;

    [PropertyDisplay("始终显示焦点目标队友", separator: true)]
    public bool ShowFocusTargetPlayer = false;

    [PropertyDisplay("显示近战范围指示器")]
    public bool ShowMeleeRangeIndicator = false;

    [SectionStart("提示", icon: FontAwesomeIcon.CommentDots)]
    // hint window settings
    [PropertyDisplay("显示开怪前遭遇提示弹窗", tooltip: "开怪前显示该遭遇的专属提示。可在弹窗中永久隐藏单个遭遇，并在该遭遇配置窗口中重新启用。")]
    public bool ShowPrePullHints = true;

    [PropertyDisplay("在独立窗口显示文本提示", tooltip: "将提示窗口与雷达分离以便独立布局")]
    public bool HintsInSeparateWindow = false;

    [PropertyDisplay("独立提示窗口透明化", depends: nameof(HintsInSeparateWindow))]
    public bool HintsInSeparateWindowTransparent = false;

    [PropertyDisplay("显示机制序列和计时提示")]
    public bool ShowMechanicTimers = true;

    [PropertyDisplay("显示全屏机制提示")]
    public bool ShowGlobalHints = true;

    [PropertyDisplay("显示玩家专属提示和警告", separator: true)]
    public bool ShowPlayerHints = true;

    [PropertyDisplay("提示文本加粗")]
    public bool BoldHintText = false;

    [PropertyDisplay("提示文本描边", tooltip: "为提示文字添加深色描边，以增强其在游戏画面上的对比度。")]
    public HintOutline HintTextOutline = HintOutline.Off;

    // Persisted separately from module-specific config so every encounter can support "Never show again". Primary actor OIDs are used as unique module IDs.
    public uint[] SuppressedPrePullHintOIDs = [];

    [JsonIgnore]
    internal HashSet<uint>? _suppressedPrePullHintOIDs;

    [SectionStart("3D 世界投影", icon: FontAwesomeIcon.Cube)]
    [PropertyDisplay("将雷达投影到 3D 世界")]
    public bool ProjectRadarInto3DWorld = false;

    [PropertyDisplay("在 3D 世界显示角色三角标记", tooltip: "显示普通角色三角标记。关闭后机制标记（含击退落点）仍会显示。", depends: nameof(ProjectRadarInto3DWorld))]
    public bool ShowActorTrianglesIn3DWorld = true;

    [PropertyDisplay("在 3D 世界中绘制竞技场轮廓", tooltip: "启用雷达 3D 投影后，可同时绘制竞技场轮廓", depends: nameof(ProjectRadarInto3DWorld))]
    public bool EnableArenaOutlineIn3DWorld = true;

    [PropertyDisplay("允许在 3D 世界绘制文本与图标广告牌", tooltip: "启用雷达 3D 投影后，可绘制文本与图标广告牌", depends: nameof(ProjectRadarInto3DWorld))]
    public bool EnableTextIconBillboards = true;

    [PropertyDisplay("广告牌高度偏移", tooltip: "广告牌相对地面的高度（米），包括视线、文本和图标。", depends: nameof(EnableTextIconBillboards), format: "%.1f 米")]
    [PropertySlider(0f, 20f, Speed = 0.1f, Logarithmic = true)]
    public float BillboardHeightOffset = 5f;

    public enum HintOutline { Off, Subtle, Strong }

    [PropertyDisplay("文本广告牌字号", tooltip: "调整 3D 世界文本广告牌大小", depends: nameof(EnableTextIconBillboards))]
    [PropertySlider(17f, 250f, Speed = 0.5f, Logarithmic = true)]
    public float TextBillboardFontSize = 110f;

    [PropertyDisplay("图标广告牌字号", tooltip: "调整 3D 世界图标广告牌大小", separator: true, depends: nameof(EnableTextIconBillboards))]
    [PropertySlider(17f, 250f, Speed = 0.5f, Logarithmic = true)]
    public float IconBillboardFontSize = 110f;

    [SectionStart("屏幕与游戏世界", icon: FontAwesomeIcon.Desktop)]
    [PropertyDisplay("玩家危险时屏幕边缘脉冲", tooltip: "出现玩家警告时，屏幕边缘会以危险边框色（敌人色）脉冲。独立于雷达与 3D 投影设置。")]
    public bool ShowScreenRiskBorder = false;

    [PropertyDisplay("屏幕危险脉冲强度", depends: nameof(ShowScreenRiskBorder))]
    [PropertySlider(0f, 10f, Speed = 0.1f)]
    public float ScreenRiskBorderIntensity = 2.5f;

    // misc. settings
    [PropertyDisplay("在游戏中显示移动提示", tooltip: "使用较少，但可以在游戏中显示箭头，指示在某些机制中移动的位置")]
    public bool ShowWorldArrows = false;

    public override void Deserialize(JsonElement j, JsonSerializerOptions ser)
    {
        base.Deserialize(j, ser);
        _disabledModuleOIDs = null;
        _expansionEnabledStates = null;
        _categoryEnabledStates = null;
        _suppressedPrePullHintOIDs = null;
    }

    public bool IsModuleEnabled(uint primaryActorOID) => !DisabledModuleOIDSet().Contains(primaryActorOID);

    public bool IncludeInSupportedFightControls(BossModuleRegistry.Info info)
        => info.Maturity != BossModuleInfo.Maturity.Dummy || MinMaturity == BossModuleInfo.Maturity.Dummy;

    public void SetModuleEnabled(uint primaryActorOID, bool enabled)
    {
        var set = DisabledModuleOIDSet();
        var disabled = set.Contains(primaryActorOID);
        if (enabled == !disabled)
        {
            return;
        }

        if (enabled)
        {
            set.Remove(primaryActorOID);
        }
        else
        {
            set.Add(primaryActorOID);
        }

        PersistDisabledModuleOIDs(set);
        Modified.Fire();
    }

    public void SetModulesEnabled(List<uint> primaryActorOIDs, bool enabled)
    {
        var set = DisabledModuleOIDSet();
        var changed = false;
        var count = primaryActorOIDs.Count;
        for (var i = 0; i < count; ++i)
        {
            changed |= enabled ? set.Remove(primaryActorOIDs[i]) : set.Add(primaryActorOIDs[i]);
        }

        if (changed)
        {
            PersistDisabledModuleOIDs(set);
            Modified.Fire();
        }
    }

    public (bool anyEnabled, bool allEnabled) ModulesEnabledState(List<uint> primaryActorOIDs)
    {
        var set = DisabledModuleOIDSet();
        var anyEnabled = false;
        var allEnabled = true;
        var count = primaryActorOIDs.Count;
        for (var i = 0; i < count; ++i)
        {
            var enabled = !set.Contains(primaryActorOIDs[i]);
            anyEnabled |= enabled;
            allEnabled &= enabled;
        }
        return (anyEnabled, count > 0 && allEnabled);
    }

    public void SetExpansionEnabled(BossModuleInfo.Expansion expansion, bool enabled)
    {
        var set = DisabledModuleOIDSet();
        var changed = false;
        foreach (var info in BossModuleRegistry.RegisteredModules.Values)
        {
            if (info.Expansion != expansion || !IncludeInSupportedFightControls(info))
            {
                continue;
            }
            changed |= enabled ? set.Remove(info.PrimaryActorOID) : set.Add(info.PrimaryActorOID);
        }

        if (changed)
        {
            PersistDisabledModuleOIDs(set);
            Modified.Fire();
        }
    }

    public void SetCategoryEnabled(BossModuleInfo.Category category, bool enabled)
    {
        var set = DisabledModuleOIDSet();
        var changed = false;
        foreach (var info in BossModuleRegistry.RegisteredModules.Values)
        {
            if (info.Category != category || !IncludeInSupportedFightControls(info))
            {
                continue;
            }
            changed |= enabled ? set.Remove(info.PrimaryActorOID) : set.Add(info.PrimaryActorOID);
        }

        if (changed)
        {
            PersistDisabledModuleOIDs(set);
            Modified.Fire();
        }
    }

    [JsonIgnore] internal (bool anyEnabled, bool allEnabled)[]? _expansionEnabledStates;
    [JsonIgnore] internal (bool anyEnabled, bool allEnabled)[]? _categoryEnabledStates;
    [JsonIgnore] internal bool _cachedIncludeDummy;

    private void EnsureEnabledStateCaches()
    {
        var includeDummy = MinMaturity == BossModuleInfo.Maturity.Dummy;
        if (_expansionEnabledStates != null && _categoryEnabledStates != null && _cachedIncludeDummy == includeDummy)
        {
            return;
        }
        _cachedIncludeDummy = includeDummy;

        const int expCount = (int)BossModuleInfo.Expansion.Count;
        const int catCount = (int)BossModuleInfo.Category.Count;
        var expStates = new (bool anyEnabled, bool allEnabled)[expCount];
        var catStates = new (bool anyEnabled, bool allEnabled)[catCount];
        Span<bool> expAny = stackalloc bool[expCount];
        Span<bool> catAny = stackalloc bool[catCount];
        for (var i = 0; i < expCount; ++i)
        {
            expStates[i] = (false, true);
        }
        for (var i = 0; i < catCount; ++i)
        {
            catStates[i] = (false, true);
        }

        var set = DisabledModuleOIDSet();
        foreach (var info in BossModuleRegistry.RegisteredModules.Values)
        {
            if (!IncludeInSupportedFightControls(info))
            {
                continue;
            }
            var enabled = !set.Contains(info.PrimaryActorOID);
            var ei = (int)info.Expansion;
            if ((uint)ei < (uint)expCount)
            {
                expAny[ei] = true;
                expStates[ei].anyEnabled |= enabled;
                expStates[ei].allEnabled &= enabled;
            }
            var ci = (int)info.Category;
            if ((uint)ci < (uint)catCount)
            {
                catAny[ci] = true;
                catStates[ci].anyEnabled |= enabled;
                catStates[ci].allEnabled &= enabled;
            }
        }

        for (var i = 0; i < expCount; ++i)
        {
            if (!expAny[i])
            {
                expStates[i].allEnabled = false;
            }
        }
        for (var i = 0; i < catCount; ++i)
        {
            if (!catAny[i])
            {
                catStates[i].allEnabled = false;
            }
        }

        _expansionEnabledStates = expStates;
        _categoryEnabledStates = catStates;
    }

    public (bool anyEnabled, bool allEnabled) ExpansionEnabledState(BossModuleInfo.Expansion expansion)
    {
        EnsureEnabledStateCaches();
        var states = _expansionEnabledStates!;
        var idx = (int)expansion;
        return (uint)idx < (uint)states.Length ? states[idx] : default;
    }

    public (bool anyEnabled, bool allEnabled) CategoryEnabledState(BossModuleInfo.Category category)
    {
        EnsureEnabledStateCaches();
        var states = _categoryEnabledStates!;
        var idx = (int)category;
        return (uint)idx < (uint)states.Length ? states[idx] : default;
    }

    private HashSet<uint> DisabledModuleOIDSet()
    {
        if (_disabledModuleOIDs != null)
        {
            return _disabledModuleOIDs;
        }

        var len = DisabledModuleOIDs.Length;
        var set = new HashSet<uint>(len);
        for (var i = 0; i < len; ++i)
        {
            set.Add(DisabledModuleOIDs[i]);
        }
        return _disabledModuleOIDs = set;
    }

    private void PersistDisabledModuleOIDs(HashSet<uint> set)
    {
        var persisted = new uint[set.Count];
        set.CopyTo(persisted);
        Array.Sort(persisted);
        DisabledModuleOIDs = persisted;
        _expansionEnabledStates = null;
        _categoryEnabledStates = null;
    }

    public bool ShowPrePullHintsFor(uint primaryActorOID) => !SuppressedPrePullHintOIDSet().Contains(primaryActorOID);

    public void SetShowPrePullHintsFor(uint primaryActorOID, bool show)
    {
        var set = SuppressedPrePullHintOIDSet();
        var suppressed = set.Contains(primaryActorOID);
        if (show == !suppressed)
        {
            return;
        }

        if (show)
        {
            set.Remove(primaryActorOID);
        }
        else
        {
            set.Add(primaryActorOID);
        }

        var persisted = new uint[set.Count];
        set.CopyTo(persisted);
        Array.Sort(persisted);
        SuppressedPrePullHintOIDs = persisted;
        Modified.Fire();
    }

    private HashSet<uint> SuppressedPrePullHintOIDSet()
    {
        if (_suppressedPrePullHintOIDs != null)
        {
            return _suppressedPrePullHintOIDs;
        }

        var len = SuppressedPrePullHintOIDs.Length;
        var set = new HashSet<uint>(len);
        for (var i = 0; i < len; ++i)
        {
            set.Add(SuppressedPrePullHintOIDs[i]);
        }
        return _suppressedPrePullHintOIDs = set;
    }
}
