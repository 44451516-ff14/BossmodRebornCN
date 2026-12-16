using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;
using System.Diagnostics;
using System.IO;

namespace BossMod.RebornUI;

internal sealed class HomePage
{
    public const string DiscordUrl = M3Support.DiscordInvite;
    public const string GitHubUrl = "https://github.com/FFXIV-CombatReborn/BossmodReborn";

    private const float LogoSize = 56f;
    private const float FeatureMinWidth = 310f;

    private readonly record struct Feature(string Title, FontAwesomeIcon Icon, string Page, string Action, string[] Points);

    private readonly DirectoryInfo? _replayDir;
    private readonly Action<string> _navigate;
    private readonly Feature[] _features;
    private readonly float[] _featureHeights;

    public HomePage(DirectoryInfo? replayDir, Action<string> navigate)
    {
        _replayDir = replayDir;
        _navigate = navigate;
        _features =
        [
            new("战斗雷达", FontAwesomeIcon.Bullseye, nameof(BossModuleConfig), "雷达设置",
            [
                "在屏幕上以小地图显示场地、玩家、首领、即将到来的范围攻击及其他机制。",
                "直接查看即将到来的范围攻击是否会命中你，无需记住每个技能的效果。",
                "适用于“支持的战斗”中列出的所有战斗。",
            ]),
            new("预设", FontAwesomeIcon.LayerGroup, SettingsWindow.PresetsPage, "编辑预设",
            [
                "使用移动和目标选择模块覆盖自动移动设置。",
                "其他插件可通过 IPC 创建和选择预设。",
            ]),
            new("技能冷却规划", FontAwesomeIcon.CalendarAlt, SettingsWindow.FightsPage, "支持的战斗",
            [
                "为支持的首领战创建技能冷却计划。",
                "按指定的时机使用你选择的技能，也可由 Rotation Solver Reborn 代替 BossMod 执行计划。",
            ]),
            new("自动移动", FontAwesomeIcon.Robot, nameof(AI.AIConfig), "自动移动设置",
            [
                "根据战斗模块在雷达上显示的安全位置移动角色。",
                "仅调整身位模式只会移动到目标的侧面或背面，不会躲避机制。",
                "与不熟悉的玩家组队时不建议使用。",
            ]),
            new("战斗回放", FontAwesomeIcon.Film, nameof(ReplayManagementConfig), "回放设置",
            [
                "用于制作战斗模块、分析模块问题以及制定技能冷却计划。",
                "寻求帮助时请附上回放。除非启用匿名化，回放中会包含角色名。",
                "可在回放设置中开启回放管理窗口或自动录制。",
            ]),
        ];
        _featureHeights = new float[_features.Length];
    }

    public void Draw()
    {
        DrawHero();
        DrawSectionTitle("功能");
        DrawFeatures();
        DrawResources();
    }

    private static void DrawHero()
    {
        var s = M3.Scheme;
        using var card = M3Card.Begin("home_hero", style: M3CardStyle.Elevated);

        var logoSize = LogoSize * M3.Scale;
        var origin = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new(logoSize));
        M3Brand.DrawLogo(ImGui.GetWindowDrawList(), origin, logoSize);
        ImGui.SameLine(0f, M3.Space3);

        float titleHeight;
        using (ImRaii.PushFont(M3.TitleLarge))
        {
            titleHeight = ImGui.GetTextLineHeight();
        }
        var blockHeight = titleHeight + M3.Space1 + ImGui.GetFrameHeight();
        ImGui.SetCursorScreenPos(new(ImGui.GetCursorScreenPos().X, origin.Y + MathF.Max(0f, (logoSize - blockHeight) * 0.5f)));
        using (ImRaii.Group())
        {
            using (ImRaii.PushFont(M3.TitleLarge))
            using (ImRaii.PushColor(ImGuiCol.Text, s.Primary))
            {
                ImGui.TextUnformatted("BossMod Reborn");
            }

            ImGui.Dummy(new(0f, M3.Space1 - ImGui.GetStyle().ItemSpacing.Y));
            M3Widgets.Pill("##home_version", M3Brand.Version, s.Primary, FontAwesomeIcon.InfoCircle);
            ImGui.SameLine(0f, M3.Space1);
            M3Widgets.Pill("##home_fork", "基于 BossMod（VBM）", s.Tertiary, FontAwesomeIcon.CodeBranch);
        }

        ImGui.SetCursorScreenPos(new(origin.X, MathF.Max(origin.Y + logoSize, ImGui.GetCursorScreenPos().Y)));
        ImGui.Dummy(new(0f, M3.Space2));
        M3Text.Draw("BossMod Reborn（BMR）提供战斗雷达、自动移动和技能冷却规划。各项功能均可单独启用或关闭。如需帮助，请前往 Combat Reborn Discord。", M3TextStyle.Muted, true);

        ImGui.Dummy(new(0f, M3.Space2));
        var flow = new M3Flow();
        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.Comments, "Discord"));
        M3Support.DiscordButton("##home_discord");
        flow.Next(M3Support.KofiButtonWidth);
        M3Support.KofiButton("##home_kofi");

        ImGui.Dummy(new(0f, M3.Space2));
        M3Widgets.Banner("##home_fork_warning", "国服版特有的问题请联系国服版维护者。请勿同时加载 VBM 和 BMR，二者同时运行未经测试，也不受支持。",
            M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
    }

    private static void DrawSectionTitle(string title)
    {
        ImGui.Dummy(new(0f, M3.Space1));
        using (ImRaii.PushFont(M3.TitleMedium))
        using (ImRaii.PushColor(ImGuiCol.Text, M3.Scheme.OnSurface))
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + M3.Space1);
            ImGui.TextUnformatted(title);
        }
        ImGui.Dummy(new(0f, M3.Space1 - ImGui.GetStyle().ItemSpacing.Y));
    }

    private void DrawFeatures()
    {
        var columns = Math.Clamp((int)(ImGui.GetContentRegionAvail().X / (FeatureMinWidth * M3.Scale)), 1, 2);
        using var table = ImRaii.Table("##home_features", columns, ImGuiTableFlags.SizingStretchSame);
        if (!table)
        {
            return;
        }

        for (var row = 0; row < _features.Length; row += columns)
        {
            var end = Math.Min(row + columns, _features.Length);
            var rowHeight = 0f;
            for (var i = row; i < end; ++i)
            {
                rowHeight = MathF.Max(rowHeight, _featureHeights[i]);
            }

            ImGui.TableNextRow();
            for (var i = row; i < end; ++i)
            {
                ImGui.TableNextColumn();
                DrawFeature(i, rowHeight);
            }
        }
    }

    private void DrawFeature(int index, float rowHeight)
    {
        ref readonly var feature = ref _features[index];
        var accent = M3.AccentFor(index);
        using var card = M3Card.Begin($"home_feature_{index}", feature.Title, feature.Icon, accent);

        var top = ImGui.GetCursorPosY();
        foreach (var point in feature.Points)
        {
            M3Text.Bullet(point, M3TextStyle.Muted, dot: accent);
        }

        var height = ImGui.GetCursorPosY() - top;
        _featureHeights[index] = height;
        if (rowHeight > height)
        {
            ImGui.SetCursorPosY(top + rowHeight);
        }

        ImGui.Dummy(new(0f, M3.Space1));
        if (M3Widgets.Button($"##home_open_{index}", feature.Action, M3ButtonStyle.Tonal, FontAwesomeIcon.ArrowRight))
        {
            _navigate(feature.Page);
        }
    }

    private void DrawResources()
    {
        using var card = M3Card.Begin("home_resources", "资源", FontAwesomeIcon.Link, M3.Scheme.Secondary);
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X - M3Card.RightInset);
        var error = "";

        if (M3List.Item("##home_cn", "国服版 GitHub", "国服版源代码、发行版本与问题反馈", leadingIcon: FontAwesomeIcon.CodeBranch, trailingIcon: FontAwesomeIcon.ExternalLinkAlt, width: width))
        {
            error = OpenLink("https://github.com/44451516-ff14/BossmodRebornCN");
        }

        if (M3List.Item("##home_afdian", "爱发电", "支持国服版维护者", leadingIcon: FontAwesomeIcon.Heart, trailingIcon: FontAwesomeIcon.ExternalLinkAlt, width: width))
        {
            error = OpenLink("https://afdian.com/a/a_44451516");
        }

        if (M3List.Item("##home_github", "上游 GitHub", "源代码、发行版本与问题反馈", leadingIcon: FontAwesomeIcon.CodeBranch, trailingIcon: FontAwesomeIcon.ExternalLinkAlt, width: width))
        {
            error = OpenLink(GitHubUrl);
        }

        if (M3List.Item("##home_replays", "回放文件夹", _replayDir?.FullName ?? "尚未设置回放文件夹", leadingIcon: FontAwesomeIcon.FolderOpen, trailingIcon: FontAwesomeIcon.ExternalLinkAlt,
            enabled: _replayDir != null, width: width, tooltip: _replayDir?.FullName))
        {
            error = OpenDirectory(_replayDir!);
        }

        if (error.Length > 0)
        {
            M3Snackbar.Show(error, severity: M3Severity.Error);
        }
    }

    public static string OpenLink(string link)
    {
        try
        {
            Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
            return "";
        }
        catch (Exception e)
        {
            Service.Log($"Error opening link {link}: {e}");
            return $"无法打开链接“{link}”，请在浏览器中手动打开。";
        }
    }

    private static string OpenDirectory(DirectoryInfo dir)
    {
        if (!dir.Exists)
        {
            return $"找不到文件夹“{dir}”。";
        }

        try
        {
            Process.Start(new ProcessStartInfo(dir.FullName) { UseShellExecute = true });
            return "";
        }
        catch (Exception e)
        {
            Service.Log($"Error opening directory {dir}: {e}");
            return $"无法打开文件夹“{dir}”，请手动打开。";
        }
    }
}
