using System.Numerics;
using Content.Client._BlackM.SpeechColor;
using Content.Client.Chat.UI;
using Content.Shared._BlackM.SpeechColor;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

// BlackM: speech bubble text color picker + live preview
public sealed partial class HumanoidProfileEditor
{
    private static readonly Color SwatchBorder = Color.FromHex("#2E2E38");
    private static readonly Color SwatchSelectedBorder = Color.FromHex("#F2F2F2");

    private readonly List<(Color Color, PanelContainer Panel)> _speechSwatches = new();
    private ColorSelectorSliders? _speechColorSliders;
    private SpeechColorPreview? _speechColorPreview;
    private bool _speechColorUpdating;

    private void InitializeSpeechColor()
    {
        _speechColorPreview = new SpeechColorPreview { HorizontalExpand = true };
        SpeechColorPreviewContainer.AddChild(_speechColorPreview);

        foreach (var preset in SpeechBubbleColors.Presets)
        {
            var color = preset;
            var panel = new PanelContainer
            {
                MinSize = new Vector2(20, 20),
                PanelOverride = MakeSwatchStyle(color, false),
            };

            var button = new ContainerButton
            {
                ToolTip = SpeechBubbleColors.ToHexNoAlpha(color),
                MouseFilter = MouseFilterMode.Stop,
            };
            button.AddChild(panel);
            button.OnPressed += _ => SetSpeechColor(color);

            SpeechColorPalette.AddChild(button);
            _speechSwatches.Add((color, panel));
        }

        _speechColorSliders = new ColorSelectorSliders { HorizontalExpand = true };
        _speechColorSliders.SelectorType = ColorSelectorSliders.ColorSelectorType.Hsv;
        _speechColorSliders.OnColorChanged += c =>
        {
            if (!_speechColorUpdating)
                SetSpeechColor(c, fromSliders: true);
        };
        SpeechColorSlidersContainer.AddChild(_speechColorSliders);

        SpeechColorAutoButton.OnPressed += _ => SetSpeechColor(null);
        SpeechColorCustomButton.OnToggled += args =>
        {
            SpeechColorSlidersContainer.Visible = args.Pressed;

            // Start tweaking from the color the player currently sees.
            if (args.Pressed && Profile is { SpeechColor: null } profile)
                SetSpeechColor(SpeechBubble.GetAutoSpeechColor(profile.Name));
        };

        NameEdit.OnTextChanged += _ => UpdateSpeechColorPreview();
        BarkPreviewEdit.OnTextChanged += _ => UpdateSpeechColorPreview();
    }

    private void SetSpeechColor(Color? color, bool fromSliders = false)
    {
        if (Profile is null)
            return;

        color = SpeechBubbleColors.Sanitize(color);
        if (Profile.SpeechColor != color)
        {
            Profile = Profile.WithSpeechColor(color);
            IsDirty = true;
        }

        // Don't push the clamped value back into the sliders while the player is dragging them.
        UpdateSpeechColorControls(updateSliders: !fromSliders);
    }

    private void UpdateSpeechColorControls()
    {
        UpdateSpeechColorControls(updateSliders: true);
    }

    private void UpdateSpeechColorControls(bool updateSliders)
    {
        if (Profile is null)
            return;

        var custom = Profile.SpeechColor;

        _speechColorUpdating = true;
        try
        {
            SpeechColorAutoButton.Pressed = custom == null;

            if (updateSliders && _speechColorSliders != null)
                _speechColorSliders.Color = custom ?? SpeechBubble.GetAutoSpeechColor(Profile.Name);

            foreach (var (color, panel) in _speechSwatches)
            {
                var selected = custom is { } c && SpeechBubbleColors.SameRgb(c, color);
                panel.PanelOverride = MakeSwatchStyle(color, selected);
            }
        }
        finally
        {
            _speechColorUpdating = false;
        }

        UpdateSpeechColorPreview();
    }

    private void UpdateSpeechColorPreview()
    {
        if (_speechColorPreview == null || Profile is null)
            return;

        var name = string.IsNullOrWhiteSpace(NameEdit.Text) ? Profile.Name : NameEdit.Text.Trim();
        var color = Profile.SpeechColor ?? SpeechBubble.GetAutoSpeechColor(name);

        var phrase = BarkPreviewEdit.Text.Trim();
        if (string.IsNullOrEmpty(phrase))
            phrase = Loc.GetString("blackm-speech-color-preview-default");

        var caption = Profile.SpeechColor == null
            ? Loc.GetString("blackm-speech-color-auto-caption")
            : SpeechBubbleColors.ToHexNoAlpha(color);

        _speechColorPreview.SetPreview(phrase, color, caption);
    }

    private static StyleBoxFlat MakeSwatchStyle(Color color, bool selected)
    {
        return new StyleBoxFlat
        {
            BackgroundColor = color,
            BorderColor = selected ? SwatchSelectedBorder : SwatchBorder,
            BorderThickness = new Thickness(selected ? 2 : 1),
        };
    }
}
