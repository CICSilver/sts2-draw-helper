using Godot;
using MapDrawHelper.Core;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

namespace MapDrawHelper.UI;

/// <summary>
/// Pure-composition floating mini control bar anchored above NMapScreen._drawingTools.
/// </summary>
public sealed class MapDrawHelperBar
{
    private readonly NMapScreen _mapScreen;
    private readonly Control? _drawingTools;
    private readonly HelperSettings _settings;
    private readonly Action _onSettingsChanged;

    private readonly PanelContainer _panel;
    private readonly Label _titleLabel;
    private readonly Dictionary<StabilizerPreset, Button> _presetButtons = new();
    private readonly Button _guideButton;

    private readonly StyleBoxFlat _activeStyle;
    private readonly StyleBoxFlat _inactiveStyle;
    private readonly StyleBoxFlat _hoverStyle;

    private bool _lastIsChinese;

    public MapDrawHelperBar(
        NMapScreen mapScreen,
        Control? drawingTools,
        HelperSettings settings,
        Action onSettingsChanged)
    {
        _mapScreen = mapScreen ?? throw new ArgumentNullException(nameof(mapScreen));
        _drawingTools = drawingTools;
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _onSettingsChanged = onSettingsChanged ?? throw new ArgumentNullException(nameof(onSettingsChanged));

        _activeStyle = CreateButtonStyle(
            bg: new Color(0.55f, 0.43f, 0.16f, 0.92f),
            border: new Color(0.95f, 0.80f, 0.36f, 0.95f));
        _inactiveStyle = CreateButtonStyle(
            bg: new Color(0.14f, 0.16f, 0.20f, 0.82f),
            border: new Color(0.45f, 0.40f, 0.28f, 0.55f));
        _hoverStyle = CreateButtonStyle(
            bg: new Color(0.26f, 0.27f, 0.31f, 0.90f),
            border: new Color(0.85f, 0.70f, 0.34f, 0.85f));

        _panel = new PanelContainer
        {
            Name = "MapDrawHelper_Bar",
            MouseFilter = Control.MouseFilterEnum.Stop,
            FocusMode = Control.FocusModeEnum.None,
            Visible = false,
            ZIndex = 5
        };

        var panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.12f, 0.88f),
            BorderColor = new Color(0.76f, 0.62f, 0.30f, 0.85f)
        };
        panelStyle.SetBorderWidthAll(1);
        panelStyle.SetCornerRadiusAll(8);
        panelStyle.SetContentMargin(Side.Left, 8f);
        panelStyle.SetContentMargin(Side.Right, 8f);
        panelStyle.SetContentMargin(Side.Top, 4f);
        panelStyle.SetContentMargin(Side.Bottom, 4f);
        _panel.AddThemeStyleboxOverride("panel", panelStyle);

        var hbox = new HBoxContainer
        {
            Name = "MapDrawHelper_HBox",
            MouseFilter = Control.MouseFilterEnum.Pass
        };
        hbox.AddThemeConstantOverride("separation", 4);
        _panel.AddChild(hbox);

        _titleLabel = new Label
        {
            Name = "MapDrawHelper_Title",
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _titleLabel.AddThemeFontSizeOverride("font_size", 13);
        _titleLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.84f, 0.58f, 0.95f));
        hbox.AddChild(_titleLabel);

        foreach (StabilizerPreset preset in StabilizerPresetExtensions.AllPresets)
        {
            var btn = CreateBarButton($"MapDrawHelper_Preset_{preset}");
            StabilizerPreset captured = preset;
            btn.Pressed += () => OnPresetClicked(captured);
            _presetButtons[preset] = btn;
            hbox.AddChild(btn);
        }

        _guideButton = CreateBarButton("MapDrawHelper_GuideToggle");
        _guideButton.Pressed += OnGuideClicked;
        hbox.AddChild(_guideButton);

        _mapScreen.AddChild(_panel);

        _lastIsChinese = IsChineseLocale();
        RefreshVisualState();
        SyncWithDrawingTools();
    }

    public void SyncWithDrawingTools()
    {
        if (!GodotObject.IsInstanceValid(_panel) || !GodotObject.IsInstanceValid(_mapScreen))
        {
            return;
        }

        if (_drawingTools is null || !GodotObject.IsInstanceValid(_drawingTools))
        {
            _panel.Visible = false;
            return;
        }

        bool isChinese = IsChineseLocale();
        if (isChinese != _lastIsChinese)
        {
            _lastIsChinese = isChinese;
            RefreshVisualState();
        }

        bool capstoneActive = NCapstoneContainer.Instance?.InUse ?? false;
        Rect2 toolsRect = _drawingTools.GetGlobalRect();
        bool hasValidLayout = toolsRect.Size.X > 1f && toolsRect.Size.Y > 1f;
        bool shouldShow = _mapScreen.IsOpen
            && _mapScreen.Visible
            && _drawingTools.Visible
            && !capstoneActive
            && hasValidLayout;
        _panel.Visible = shouldShow;
        _panel.Modulate = _drawingTools.Modulate;

        if (!shouldShow)
        {
            return;
        }

        Rect2 viewportRect = _mapScreen.GetViewportRect();
        Vector2 minSize = _panel.GetCombinedMinimumSize();
        Vector2 panelSize = new(
            MathF.Max(_panel.Size.X, minSize.X),
            MathF.Max(_panel.Size.Y, minSize.Y));

        const float margin = 8f;
        const float verticalGap = 10f;

        float targetX = toolsRect.Position.X + (toolsRect.Size.X - panelSize.X) * 0.5f;
        float targetY = toolsRect.Position.Y - panelSize.Y - verticalGap;

        float maxX = MathF.Max(margin, viewportRect.Size.X - panelSize.X - margin);
        float maxY = MathF.Max(margin, viewportRect.Size.Y - panelSize.Y - margin);

        _panel.GlobalPosition = new Vector2(
            Math.Clamp(targetX, margin, maxX),
            Math.Clamp(targetY, margin, maxY));
    }

    public void RefreshVisualState()
    {
        if (!GodotObject.IsInstanceValid(_panel))
        {
            return;
        }

        bool isChinese = IsChineseLocale();
        _lastIsChinese = isChinese;

        _titleLabel.Text = isChinese ? "稳笔" : "Smooth";
        string tooltip = isChinese
            ? "拉绳稳笔防抖（快捷键 [ / ] 切换档位；落笔按住 Alt 临时直画）"
            : "Lazy-brush stroke stabilizer (Hotkeys [ / ] to switch; hold Alt when starting to draw raw)";
        _panel.TooltipText = tooltip;
        _titleLabel.TooltipText = tooltip;

        foreach (var (preset, btn) in _presetButtons)
        {
            btn.Text = preset.GetLabel(isChinese);
            btn.TooltipText = tooltip;
            ApplyButtonActiveStyle(btn, _settings.Preset == preset);
        }

        _guideButton.Text = isChinese ? "引导" : "Guide";
        _guideButton.TooltipText = tooltip;
        ApplyButtonActiveStyle(_guideButton, _settings.ShowGuide);
    }

    public bool IsGlobalPointInside(Vector2 globalPos)
    {
        if (!GodotObject.IsInstanceValid(_panel) || !_panel.IsVisibleInTree())
        {
            return false;
        }

        return _panel.GetGlobalRect().HasPoint(globalPos);
    }

    private void OnPresetClicked(StabilizerPreset preset)
    {
        if (_settings.Preset == preset)
        {
            return;
        }

        _settings.Preset = preset;
        _settings.Save();
        RefreshVisualState();
        _onSettingsChanged();
    }

    private void OnGuideClicked()
    {
        _settings.ShowGuide = !_settings.ShowGuide;
        _settings.Save();
        RefreshVisualState();
        _onSettingsChanged();
    }

    private void ApplyButtonActiveStyle(Button btn, bool active)
    {
        StyleBoxFlat normal = active ? _activeStyle : _inactiveStyle;
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", active ? _activeStyle : _hoverStyle);
        btn.AddThemeStyleboxOverride("pressed", _activeStyle);
        btn.AddThemeStyleboxOverride("focus", normal);

        Color textColor = active
            ? new Color(1.0f, 0.96f, 0.82f, 1.0f)
            : new Color(0.84f, 0.84f, 0.86f, 0.92f);
        btn.AddThemeColorOverride("font_color", textColor);
        btn.AddThemeColorOverride("font_hover_color", new Color(1.0f, 0.98f, 0.90f, 1.0f));
        btn.AddThemeColorOverride("font_pressed_color", new Color(1.0f, 0.98f, 0.90f, 1.0f));
    }

    private static Button CreateBarButton(string name)
    {
        var btn = new Button
        {
            Name = name,
            FocusMode = Control.FocusModeEnum.None,
            MouseFilter = Control.MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(28f, 24f)
        };
        btn.AddThemeFontSizeOverride("font_size", 12);
        return btn;
    }

    private static StyleBoxFlat CreateButtonStyle(Color bg, Color border)
    {
        var style = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border
        };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(5);
        style.SetContentMargin(Side.Left, 7f);
        style.SetContentMargin(Side.Right, 7f);
        style.SetContentMargin(Side.Top, 2f);
        style.SetContentMargin(Side.Bottom, 2f);
        return style;
    }

    private static bool IsChineseLocale()
    {
        try
        {
            string? lang = LocManager.Instance?.Language;
            if (string.IsNullOrWhiteSpace(lang))
            {
                return true;
            }

            return lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return true;
        }
    }
}
