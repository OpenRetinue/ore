// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;

namespace Ore.Godot;

/// <summary>Lies black and silent over what is played before the first second that is to be seen, and says what is wrong.</summary>
internal sealed partial class PreviewCover : CanvasLayer
{
    private const int OverAll = 128;

    private readonly ColorRect _black = new() { Color = Colors.Black };
    private readonly Label _text = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private bool _wasMute;

    public PreviewCover()
    {
        Layer = OverAll;
        _black.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _text.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        using StyleBoxFlat box = new() { BgColor = new Color(0, 0, 0, 0.75f) };
        _text.AddThemeStyleboxOverride("normal", box);
        AddChild(_black);
        AddChild(_text);
        _black.Visible = false;
        IsShown = true;
    }

    public string Text
    {
        set => _text.Text = value;
    }

    /// <summary>Whether the text is to be read without the black too.</summary>
    public bool KeepsText
    {
        get;
        set
        {
            field = value;
            _text.Visible = value || IsShown;
        }
    }

    public bool IsShown
    {
        get => _black.Visible;
        set
        {
            if (value == IsShown)
            {
                return;
            }
            _black.Visible = value;
            _text.Visible = value || KeepsText;
            if (value)
            {
                _wasMute = AudioServer.IsBusMute(0);
            }
            AudioServer.SetBusMute(0, value || _wasMute);
        }
    }

    public override void _ExitTree() => IsShown = false;
}
