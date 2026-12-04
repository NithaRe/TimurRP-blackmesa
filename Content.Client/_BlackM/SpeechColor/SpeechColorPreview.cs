using System.Numerics;
using Content.Client.Chat.UI;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.SpeechColor;

public sealed class SpeechColorPreview : BoxContainer
{
    private const float CharsPerSecond = 26f;
    private const float HoldSeconds = 2.2f;
    private const float PauseSeconds = 0.45f;

    private static readonly Color CaptionColor = Color.FromHex("#5E5E6B");

    private readonly IResourceCache _cache;
    private readonly BoxContainer _stage;
    private readonly Label _caption;

    private OutlinedText? _text;
    private string _phrase = string.Empty;
    private Color _color = Color.White;
    private float _elapsed;
    private int _revealed;

    public SpeechColorPreview()
    {
        _cache = IoCManager.Resolve<IResourceCache>();

        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;

        _stage = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            MinSize = new Vector2(0, 36),
        };

        _caption = new Label
        {
            FontColorOverride = CaptionColor,
            HorizontalAlignment = HAlignment.Left,
        };

        AddChild(_stage);
        AddChild(_caption);
    }

    public void SetPreview(string phrase, Color color, string caption)
    {
        _caption.Text = caption;

        if (_text != null && phrase == _phrase)
        {
            if (color != _color)
            {
                _color = color;
                _text.SetColor(color);
            }

            return;
        }

        _phrase = phrase;
        _color = color;
        Restart();
    }

    private void Restart()
    {
        _stage.RemoveAllChildren();
        _text = new OutlinedText(
            _phrase,
            SpeechBubble.GetBubbleFont(_cache),
            _color,
            Color.Black,
            SpeechBubble.DefaultOutlineThickness,
            SpeechBubble.SpeechMaxWidth,
            false)
        {
            HorizontalAlignment = HAlignment.Left,
        };
        _text.SetLineAlignment(HAlignment.Left);
        _stage.AddChild(_text);

        _elapsed = -PauseSeconds;
        _revealed = 0;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_text == null || !VisibleInTree)
            return;

        _elapsed += args.DeltaSeconds;

        var total = _text.TotalLength;
        var target = Math.Clamp((int) (_elapsed * CharsPerSecond), 0, total);
        if (target != _revealed)
        {
            _revealed = target;
            _text.SetRevealed(target);
        }

        if (_elapsed > total / CharsPerSecond + HoldSeconds)
            Restart();
    }
}
