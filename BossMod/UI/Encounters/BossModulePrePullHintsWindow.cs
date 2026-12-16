using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using RebornMaterial;

namespace BossMod;

public sealed class BossModulePrePullHintsWindow : RebornUI.RebornWindow
{
    private const string WindowID = "###Boss module pre-pull hints";
    private const string NeverShowTooltip = "可在此战斗的设置中重新开启此弹窗。";

    private readonly BossModuleManager _mgr;
    private BossModule? _displayedModule;
    private BossModule? _dismissedModule;
    private BossModule? _lastTitleModule;
    private string? _lastTitleName;
    private bool _permanentlySuppressing;

    public BossModulePrePullHintsWindow(BossModuleManager mgr) : base(WindowID, false, new(450f, 180f))
    {
        _mgr = mgr;
        RespectCloseHotkey = false;
    }

    public override void PreOpenCheck()
    {
        var module = _mgr.ActiveModule;
        _displayedModule = module;

        var config = BossModuleManager.Config;
        var show = config.ShowPrePullHints && module != null && module.StateMachine.ActiveState == null && module.Info is { HasPrePullHints: true } info
            && module.PrePullHints.Length > 0 && config.ShowPrePullHintsFor(info.PrimaryActorOID) && !ReferenceEquals(module, _dismissedModule);

        IsOpen = show;
        if (show)
        {
            var actorName = module!.PrimaryActor.Name;
            if (!ReferenceEquals(_lastTitleModule, module) || _lastTitleName != actorName)
            {
                _lastTitleModule = module;
                _lastTitleName = actorName;
                var encounterName = string.IsNullOrEmpty(actorName) ? module.GetType().Name : actorName;
                WindowName = $"开战前提示：{encounterName}{WindowID}";
            }
        }
    }

    public override void Draw()
    {
        var module = _displayedModule;
        if (module == null)
        {
            return;
        }

        if (M3.IsInitialized)
        {
            DrawThemed(module);
        }
    }

    private void DrawThemed(BossModule module)
    {
        M3Text.Draw("开战前提示", M3TextStyle.Heading);
        ImGui.Dummy(new(0f, M3.Space1));
        using (ImRaii.TextWrapPos(0f))
        {
            var hints = module.PrePullHints;
            var len = hints.Length;
            for (var i = 0; i < len; ++i)
            {
                M3Text.Bullet(hints[i]);
            }
        }

        M3Widgets.Divider(6f);

        if (M3Widgets.Button("##dismiss", "暂时关闭", M3ButtonStyle.Filled, FontAwesomeIcon.Check))
        {
            Dismiss(module);
        }

        ImGui.SameLine(0f, M3.Space2);
        if (M3Widgets.Button("##never", "不再显示", M3ButtonStyle.Text, FontAwesomeIcon.EyeSlash, tooltip: NeverShowTooltip))
        {
            NeverShowAgain(module);
        }
    }

    private void Dismiss(BossModule module)
    {
        _dismissedModule = module;
        IsOpen = false;
    }

    private void NeverShowAgain(BossModule module)
    {
        _permanentlySuppressing = true;
        if (module.Info != null)
        {
            BossModuleManager.Config.SetShowPrePullHintsFor(module.Info.PrimaryActorOID, false);
        }
        IsOpen = false;
    }

    protected override void PostDrawThemed()
    {
        base.PostDrawThemed();
        // Closing with the title-bar X should behave like "暂时关闭" rather than reopening next frame.
        if (!IsOpen && _displayedModule != null && !_permanentlySuppressing)
        {
            _dismissedModule = _displayedModule;
        }
        _permanentlySuppressing = false;
    }
}
