using BossMod.Autorotation;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;

namespace BossMod.RebornUI;

internal sealed class PlansPage(PlanDatabase db, WorldState ws, Func<BossModuleRegistry.Info, string> dutyName)
{
    private string _search = "";
    private Type? _selected;
    private int _newJob = -1;
    private List<BossModuleRegistry.Info>? _encounters;
    private readonly Dictionary<Type, (string Name, string Duty)> _names = [];
    private static readonly string[] _jobLabels = Array.ConvertAll(PlanFactory.Jobs, j => j.ToString());

    public void Focus(Type encounter)
    {
        _selected = encounter;
        _search = "";
    }

    public void Draw()
    {
        var avail = ImGui.GetContentRegionAvail();
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var listWidth = MathF.Min(340f * M3.Scale, avail.X * 0.42f);
        using (var child = ImRaii.Child("cdplans_list", new(listWidth, avail.Y), true))
        {
            if (child)
            {
                DrawList();
            }
        }
        ImGui.SameLine(0f, spacing);
        using (var child = ImRaii.Child("cdplans_detail", new(MathF.Max(1f, avail.X - listWidth - spacing), avail.Y), true))
        {
            if (child)
            {
                DrawDetail();
            }
        }
    }

    private List<BossModuleRegistry.Info> Encounters
    {
        get
        {
            if (_encounters == null)
            {
                _encounters = [];
                foreach (var info in BossModuleRegistry.RegisteredModules.Values)
                {
                    if (info.PlanLevel > 0)
                    {
                        _encounters.Add(info);
                    }
                }
                _encounters.Sort((a, b) => a.Expansion != b.Expansion ? a.Expansion.CompareTo(b.Expansion) : a.Category != b.Category ? a.Category.CompareTo(b.Category) : a.SortOrder.CompareTo(b.SortOrder));
            }
            return _encounters;
        }
    }

    private (string Name, string Duty) Names(BossModuleRegistry.Info info)
    {
        if (!_names.TryGetValue(info.ModuleType, out var names))
        {
            var boss = info.NameID != 0 ? ModuleViewer.BNpcName(info.NameID) : info.ModuleType.Name;
            names = _names[info.ModuleType] = (boss, dutyName(info));
        }
        return names;
    }

    private void DrawList()
    {
        M3Widgets.SearchField("##cdplans_search", "搜索战斗", ref _search, ImGui.GetContentRegionAvail().X);
        ImGui.Dummy(new(0f, M3.Space1));

        BossModuleInfo.Expansion? lastExpansion = null;
        foreach (var info in Encounters)
        {
            var (name, duty) = Names(info);
            if (_search.Length > 0 && !name.Contains(_search, StringComparison.OrdinalIgnoreCase) && !duty.Contains(_search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (lastExpansion != info.Expansion)
            {
                lastExpansion = info.Expansion;
                M3Widgets.SectionLabel(info.Expansion.ToString());
            }

            var (count, active) = PlanSummary(info.ModuleType);
            var suffix = count == 0 ? "" : active ? $"  ({count}，已启用)" : $"  ({count})";
            if (ImGui.Selectable($"{name}{suffix}##{info.ModuleType.FullName}", _selected == info.ModuleType))
            {
                _selected = info.ModuleType;
            }
            if (ImGui.IsItemHovered())
            {
                M3Tooltip.Show(duty);
            }
        }
    }

    private (int Count, bool Active) PlanSummary(Type encounter)
    {
        if (!db.Plans.TryGetValue(encounter, out var perClass))
        {
            return (0, false);
        }
        var count = 0;
        var active = false;
        foreach (var list in perClass.Values)
        {
            count += list.Plans.Count;
            active |= list.SelectedIndex >= 0;
        }
        return (count, active);
    }

    private void DrawDetail()
    {
        var info = _selected != null ? BossModuleRegistry.FindByType(_selected) : null;
        if (info == null)
        {
            M3Widgets.EmptyState("##cdplans_empty", "选择战斗", "在左侧选择战斗，即可查看、创建和编辑该战斗的冷却计划。", FontAwesomeIcon.CalendarAlt);
            return;
        }

        var (name, duty) = Names(info);
        M3Text.Draw(name, M3TextStyle.Heading);
        M3Text.Draw($"{duty} - 计划按 {info.PlanLevel} 级制定", M3TextStyle.Muted);
        ImGui.Dummy(new(0f, M3.Space2));

        DrawCreateRow(info);
        ImGui.Dummy(new(0f, M3.Space2));

        var any = false;
        foreach (var job in PlanFactory.Jobs)
        {
            var list = db.GetPlans(info.ModuleType, job);
            if (list.Plans.Count == 0)
            {
                continue;
            }
            any = true;
            M3Widgets.SectionLabel(job.ToString());
            for (var i = 0; i < list.Plans.Count; ++i)
            {
                if (DrawPlanRow(info, job, list, i))
                {
                    break;
                }
            }
        }

        if (!any)
        {
            M3Widgets.EmptyState("##cdplans_none", "暂无计划", "创建初始计划，为全屏攻击和死刑自动安排本职业的减伤技能，再在编辑器中调整。", FontAwesomeIcon.ClipboardList);
        }
    }

    private void DrawCreateRow(BossModuleRegistry.Info info)
    {
        if (_newJob < 0)
        {
            var playerClass = ws.Party.Player()?.Class ?? Class.None;
            _newJob = Math.Max(0, Array.IndexOf(PlanFactory.Jobs, playerClass));
        }

        M3Widgets.Combo("##cdplans_job", ref _newJob, _jobLabels, 110f * M3.Scale);
        ImGui.SameLine();
        if (M3Widgets.Button("##cdplans_starter", "初始计划", M3ButtonStyle.Filled, FontAwesomeIcon.Magic, tooltip: "创建计划，自动为全屏攻击安排本职业的减伤技能，坦克还会为死刑安排减伤"))
        {
            CreatePlan(info, PlanFactory.Jobs[_newJob], true);
        }
        ImGui.SameLine();
        if (M3Widgets.Button("##cdplans_new", "空白计划", M3ButtonStyle.Tonal, FontAwesomeIcon.Plus, tooltip: "创建仅包含本职业辅助技能轨道的空白计划"))
        {
            CreatePlan(info, PlanFactory.Jobs[_newJob], false);
        }
        ImGui.SameLine();
        if (M3Widgets.Button("##cdplans_import", "导入", M3ButtonStyle.Outlined, FontAwesomeIcon.Paste, tooltip: "从剪贴板导入计划分享码或 JSON"))
        {
            Import();
        }
    }

    private void CreatePlan(BossModuleRegistry.Info info, Class job, bool starter)
    {
        var plan = PlanFactory.Create(info, job, PlanFactory.NextName(db, info.ModuleType, job));
        var added = 0;
        if (starter && PlanTemplates.BuildTree(plan) is { } tree)
        {
            added = PlanTemplates.AddStarterEntries(plan, tree);
        }
        AddPlan(plan);
        UIPlanDatabaseEditor.StartPlanEditor(db, plan);
        if (starter)
        {
            M3Snackbar.Show(added > 0 ? $"已为全屏攻击和死刑安排 {added} 次技能" : "无法为该职业和战斗自动安排减伤");
        }
    }

    private void AddPlan(Plan plan)
    {
        var list = db.GetPlans(plan.Encounter, plan.Class);
        db.ModifyPlan(null, plan);
        if (list.SelectedIndex < 0)
        {
            list.SelectedIndex = list.Plans.IndexOf(plan);
            db.ModifyManifest(plan.Encounter, plan.Class);
        }
    }

    private void Import()
    {
        var plan = PlanShare.Decode(M3Layout.ReadClipboard(), out var error);
        if (plan == null)
        {
            M3Snackbar.Show(error, severity: M3Severity.Error);
            return;
        }
        if (db.GetPlans(plan.Encounter, plan.Class).Plans.Exists(p => p.Name == plan.Name))
        {
            plan.Name = $"{plan.Name}（已导入）";
        }
        AddPlan(plan);
        _selected = plan.Encounter;
        M3Snackbar.Show($"已为 {plan.Class} 导入“{plan.Name}”", severity: M3Severity.Success);
    }

    private bool DrawPlanRow(BossModuleRegistry.Info info, Class job, PlanDatabase.PlanList list, int index)
    {
        var plan = list.Plans[index];
        var active = list.SelectedIndex == index;
        using var id = ImRaii.PushId(plan.Guid);
        if (M3Widgets.IconButton("##active", active ? FontAwesomeIcon.CheckCircle : FontAwesomeIcon.Circle, active ? "当前计划已启用，点击停用" : "在本场战斗中启用此计划", tint: active ? M3.Scheme.Primary : null))
        {
            list.SelectedIndex = active ? -1 : index;
            db.ModifyManifest(info.ModuleType, job);
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(plan.Name);
        var (entries, readable) = PlanFactory.CountEntries(plan);
        ImGui.SameLine();
        M3Text.Draw($"共 {entries} 项，Rotation Solver Reborn 可读取其中 {readable} 项", M3TextStyle.Faint);

        var buttons = 4;
        var size = ImGui.GetFrameHeight();
        ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionMax().X - buttons * (size + ImGui.GetStyle().ItemSpacing.X)));
        if (M3Widgets.IconButton("##edit", FontAwesomeIcon.Edit, "编辑"))
        {
            UIPlanDatabaseEditor.StartPlanEditor(db, plan);
        }
        ImGui.SameLine();
        if (M3Widgets.IconButton("##dup", FontAwesomeIcon.Copy, "创建副本"))
        {
            db.ModifyPlan(null, PlanFactory.Duplicate(plan, $"{plan.Name}（副本）"));
            return true;
        }
        ImGui.SameLine();
        if (M3Widgets.IconButton("##export", FontAwesomeIcon.ShareAlt, "将分享码复制到剪贴板"))
        {
            ImGui.SetClipboardText(PlanShare.Encode(plan));
            M3Snackbar.Show($"已复制“{plan.Name}”的分享码");
        }
        ImGui.SameLine();
        if (M3Widgets.IconButton("##delete", FontAwesomeIcon.Trash, "删除（按住 Shift 点击）"))
        {
            if (ImGui.GetIO().KeyShift)
            {
                db.ModifyPlan(plan, null);
                return true;
            }
            M3Snackbar.Show("按住 Shift 点击即可删除计划");
        }
        return false;
    }
}
