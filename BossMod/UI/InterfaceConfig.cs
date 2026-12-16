using Dalamud.Interface;
using RebornMaterial;
using System.Text.Json;

namespace BossMod.RebornUI;

[ConfigDisplay(Name = "界面", Order = -2, Tags = ["theme", "accent", "scale", "size", "material", "animation", "motion"])]
public sealed class InterfaceConfig : ConfigNode, IM3Settings
{
    [SectionStart("主题", icon: FontAwesomeIcon.Palette)]
    [PropertyDisplay("强调色", tooltip: "整个界面的配色由此颜色生成。可选择预设色，或点击最后一个色块自定义。")]
    public Color AccentColor = Color.FromRGBA(0x5BA7B7FF);

    [PropertyDisplay("文字大小", tooltip: "在 Dalamud 字体大小的基础上，缩放主题窗口中的文字。", format: "%.2fx", step: 0.05f)]
    [PropertySlider(0.75f, 2f)]
    public float TextScale = 1f;

    [PropertyDisplay("控件大小", tooltip: "缩放按钮、开关、输入框等控件。", format: "%.2fx", step: 0.05f)]
    [PropertySlider(0.75f, 2f)]
    public float ElementScale = 1f;

    [PropertyDisplay("控件间距", tooltip: "缩放控件周围及控件之间的留白，不改变控件本身大小。", format: "%.2fx", step: 0.05f)]
    [PropertySlider(0.5f, 2f)]
    public float PaddingScale = 1f;

    [PropertyDisplay("动画时长", tooltip: "调整主题窗口动画的时长；设为 0 可关闭动画。", format: "%.0f%", step: 0.05f, factor: 100f)]
    [PropertySlider(0f, 2f)]
    public float MotionScale = 1f;

    [PropertyDisplay("紧凑布局", tooltip: "缩小留白和行高，让屏幕显示更多设置。")]
    public bool CompactSettings = false;

    [PropertyDisplay("直接显示说明", tooltip: "在设置名称下方显示说明。关闭后，将鼠标悬停在设置上即可查看。")]
    public bool InlineDescriptions = true;

    [PropertyDisplay("侧栏仅显示图标", tooltip: "将侧栏收窄为一列图标。将鼠标悬停在图标上即可查看名称。")]
    public bool IconSidebar = false;

    public readonly record struct WindowAppearance(float? Opacity, float? Blur);

    public Dictionary<string, WindowAppearance> WindowAppearances = [];

    public override void Deserialize(JsonElement json, JsonSerializerOptions options)
    {
        base.Deserialize(json, options);
        TextScale = ClampScale(TextScale, 0.75f, 2f);
        ElementScale = ClampScale(ElementScale, 0.75f, 2f);
        PaddingScale = ClampScale(PaddingScale, 0.5f, 2f);
        MotionScale = ClampScale(MotionScale, 0f, 2f);
        AccentColor = Color.FromFloat4(AccentColor.ToFloat4() with { W = 1f });
    }

    internal void RestoreWindowAppearance(M3FoldWindow window)
    {
        var saved = WindowAppearances.GetValueOrDefault(UIWindow.WindowId(window.WindowName));
        window.WindowOpacity = saved.Opacity is float opacity && float.IsFinite(opacity) && opacity < 0.995f
            ? Math.Clamp(opacity, 0.1f, 1f) : null;
        window.BackgroundBlur = saved.Blur is float blur && float.IsFinite(blur) && blur > 0.005f
            ? Math.Clamp(blur, 0f, 1f) : null;
    }

    internal bool SaveWindowAppearance(M3FoldWindow window, bool themeChanged = false, bool notify = true)
    {
        var key = UIWindow.WindowId(window.WindowName);
        var next = new WindowAppearance(window.WindowOpacity, window.BackgroundBlur);
        if (WindowAppearances.GetValueOrDefault(key) != next)
        {
            var updated = new Dictionary<string, WindowAppearance>(WindowAppearances);
            if (next == default)
            {
                updated.Remove(key);
            }
            else
            {
                updated[key] = next;
            }

            WindowAppearances = updated;
            themeChanged = true;
        }

        if (themeChanged && notify)
        {
            Modified.Fire();
        }

        return themeChanged;
    }

    private static float ClampScale(float value, float min, float max)
        => float.IsFinite(value) ? Math.Clamp(value, min, max) : 1f;

    Vector4 IM3Settings.UiAccentColor
    {
        get => AccentColor.ToFloat4();
        set => AccentColor = Color.FromFloat4(value);
    }

    float IM3Settings.UiTextScale
    {
        get => TextScale;
        set => TextScale = value;
    }

    float IM3Settings.UiElementScale
    {
        get => ElementScale;
        set => ElementScale = value;
    }

    float IM3Settings.UiPaddingScale
    {
        get => PaddingScale;
        set => PaddingScale = value;
    }

    float IM3Settings.UiMotionScale
    {
        get => MotionScale;
        set => MotionScale = value;
    }

    bool IM3Settings.UiIconSidebar
    {
        get => IconSidebar;
        set => IconSidebar = value;
    }

    bool IM3Settings.UiCompactLayout
    {
        get => CompactSettings;
        set => CompactSettings = value;
    }

    bool IM3Settings.UiInlineDescriptions
    {
        get => InlineDescriptions;
        set => InlineDescriptions = value;
    }

    bool IM3Settings.UiDescriptionTooltips => !InlineDescriptions;
}
