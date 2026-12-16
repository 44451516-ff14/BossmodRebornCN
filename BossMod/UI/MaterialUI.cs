using BossMod.AI;
using BossMod.Autorotation;
using Dalamud.Interface;
using Dalamud.Plugin;
using RebornMaterial;
using System.IO;

namespace BossMod.RebornUI;

internal static class MaterialUI
{
    private static IDalamudPluginInterface? _dalamud;
    private static InterfaceConfig? _interfaceConfig;
    private static SettingsWindow? _settings;
    private static readonly List<FoldHost> _folds = [];
    private static bool _frameFailed;

    internal static bool ReducedMotion => _dalamud?.UiBuilder.ShouldUseReducedMotion ?? false;

    public static void Start(IDalamudPluginInterface dalamud, WorldState ws, PresetDatabase presets, PlanDatabase plans, PlanManager rotation, AIManager ai, DirectoryInfo replayDir)
    {
        try
        {
            StartCore(dalamud, ws, presets, plans, rotation, ai, replayDir);
        }
        catch (Exception ex)
        {
            Service.Logger.Error(ex, "[RebornUI] Failed to start; the settings window is unavailable");
            Stop();
        }
    }

    private static void StartCore(IDalamudPluginInterface dalamud, WorldState ws, PresetDatabase presets, PlanDatabase plans, PlanManager rotation, AIManager ai, DirectoryInfo replayDir)
    {
        M3.ElementBaseline = M3Appearance.StandardElementBaseline;
        _interfaceConfig = Service.Config.Get<InterfaceConfig>();
        M3.Initialize(dalamud, _interfaceConfig);
        M3Brand.Name = "BossMod Reborn";
        M3Brand.Version = $"v{typeof(MaterialUI).Assembly.GetName().Version}";
        M3Brand.FallbackIcon = FontAwesomeIcon.Dragon;
        M3Brand.SetLogoResource(typeof(MaterialUI).Assembly, "BossMod.RebornUI.Images.Logo.png");
        M3Appearance.ApplyDensity();
        _dalamud = dalamud;

        dalamud.UiBuilder.Draw += BeginFrame;

        _settings = new(Service.Config, ws, replayDir, presets, plans);

        var rotationHost = FoldHost.Wrap<PlanWindow>("冷却计划", new(400f, 400f), new() { MinimumSize = new(260f, 140f), MaximumSize = new(5000f, 5000f) },
            () => RotationStatus(rotation, ai), ["编辑预设"]);
        if (rotationHost != null)
        {
            _folds.Add(rotationHost);
        }

        var aiHost = FoldHost.Wrap<AIManagementWindow>("自动移动", new(460f, 540f), new() { MinimumSize = new(300f, 160f), MaximumSize = new(5000f, 5000f) },
            () => AIStatus(ai), null, new FoldHost.HostAction(FontAwesomeIcon.Cog, "打开自动移动设置", () => OpenSettings(nameof(AIConfig))));
        if (aiHost != null)
        {
            aiHost.FoldedAction = new(() => ai.Beh != null, on => AIControls.SetEnabled(ai, on),
                FontAwesomeIcon.Pause, "停止自动移动", FontAwesomeIcon.Play, "启动自动移动");
            _folds.Add(aiHost);
        }
    }

    public static bool OpenPlans(Type encounter)
    {
        if (_settings == null)
        {
            return false;
        }

        _settings.OpenPlans(encounter);
        return true;
    }

    public static bool OpenSettings(string page = "")
    {
        if (_settings == null)
        {
            return false;
        }

        _settings.Open(SettingsWindow.PageForTabName(page));
        return true;
    }

    public static bool OpenEncounterSettings(BossModuleRegistry.Info info, WorldState ws)
    {
        if (_settings == null)
        {
            return false;
        }

        _ = new EncounterSettingsWindow(info, ws);
        return true;
    }

    public static void Stop()
    {
        if (_dalamud == null)
        {
            return;
        }

        var dalamud = _dalamud;
        dalamud.UiBuilder.Draw -= BeginFrame;
        Try(() =>
        {
            var appearanceChanged = false;
            if (Service.WindowSystem is { } system)
            {
                foreach (var window in system.Windows)
                {
                    appearanceChanged |= window switch
                    {
                        RebornFoldWindow fold => fold.SaveAppearance(notify: false),
                        RebornPanelWindow panel => panel.SaveAppearance(notify: false),
                        _ => false
                    };
                }
            }

            if (appearanceChanged)
            {
                Service.Config.SaveToFile(dalamud.ConfigFile);
            }
        });
        foreach (var fold in _folds)
        {
            Try(fold.Dispose);
        }
        _folds.Clear();
        if (_settings != null)
        {
            Try(_settings.Dispose);
            _settings = null;
        }
        Try(M3.Dispose);
        ModuleViewer.ResetIconCache();
        _lastRotationPresetName = null;
        _lastRotationStatus = "";
        _interfaceConfig = null;
        _dalamud = null;
        _frameFailed = false;
    }

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Service.Logger.Error(ex, "[RebornUI] Cleanup failed");
        }
    }

    private static void BeginFrame()
    {
        if (_frameFailed)
        {
            return;
        }

        try
        {
            if (_interfaceConfig != null)
            {
                M3Appearance.ApplyDensity();
            }
            M3.BeginFrame();
        }
        catch (Exception ex)
        {
            _frameFailed = true;
            Service.Logger.Error(ex, "[RebornUI] Per-frame update failed; it's off until the plugin reloads");
        }
    }

    private static string? _lastRotationPresetName;
    private static string _lastRotationStatus = "";

    private static (string, Vector4?) RotationStatus(PlanManager rotation, AIManager ai)
    {
        if (rotation.PlanSuspended)
        {
            return ("计划已暂停", M3.Scheme.Error);
        }
        var preset = ai.Preset;
        if (preset == null)
        {
            return ("当前没有启用预设", null);
        }
        var name = preset.Name;
        if (_lastRotationPresetName != name)
        {
            _lastRotationPresetName = name;
            _lastRotationStatus = $"运行中：{name}";
        }
        return (_lastRotationStatus, M3.Severity(M3Severity.Success));
    }

    private static (string, Vector4?) AIStatus(AIManager ai)
    {
        var (text, severity) = AIControls.Status(ai);
        return (text, severity is { } s ? M3.Severity(s) : null);
    }
}
