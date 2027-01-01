// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Linq;
using Godot;

namespace Ore.Godot;

/// <summary>Says in the window of a <see cref="ScenePreview"/> which second of the scene is shown and how it goes on, and lists the keys. Its parts keep their size while numbers run.</summary>
internal sealed partial class PreviewStrip : CanvasLayer
{
    private const int OverCover = 129;
    private const int Margin = 8;

    private readonly PanelContainer _keys = new() { Visible = false };
    private readonly Label _second = new();
    private readonly Label _state = new();
    private readonly Label _speed = new();
    private readonly Label _loop = new();

    public PreviewStrip()
    {
        Layer = OverCover;
        VBoxContainer all = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        all.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft, Control.LayoutPresetMode.Minsize, Margin);
        all.GrowVertical = Control.GrowDirection.Begin;
        AddChild(all);
        GridContainer list = new() { Columns = 2 };
        list.AddThemeConstantOverride("h_separation", 2 * Margin);
        foreach (string text in PreviewKeys.List.SelectMany(static one => new[] { one.Keys, one.Words }))
        {
            list.AddChild(new Label { Text = text });
        }
        HBoxContainer line = new();
        line.AddThemeConstantOverride("separation", 2 * Margin);
        foreach (Label part in (Label[])[_second, _state, _speed, _loop, new Label { Text = "? keys" }])
        {
            line.AddChild(part);
        }
        PanelContainer strip = new() { SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        strip.AddChild(line);
        _keys.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        _keys.AddChild(list);
        foreach (PanelContainer panel in (PanelContainer[])[_keys, strip])
        {
            using StyleBoxFlat box = new() { BgColor = new Color(0, 0, 0, 0.75f) };
            box.SetContentMarginAll(Margin / 2);
            panel.AddThemeStyleboxOverride("panel", box);
            panel.MouseFilter = Control.MouseFilterEnum.Ignore;
            all.AddChild(panel);
        }
    }

    public bool ShowsKeys
    {
        get => _keys.Visible;
        set => _keys.Visible = value;
    }

    public override void _Ready()
    {
        Widen(_second, "0000.00 s");
        Widen(_state, "goes to 0000.00 s");
        Widen(_speed, "0.25x");
        Widen(_loop, "loop 0000.00-0000.00 s");

        static void Widen(Label part, string widest) =>
            part.CustomMinimumSize = new(part.GetThemeFont("font").GetStringSize(widest, fontSize: part.GetThemeFontSize("font_size")).X, 0);
    }

    /// <summary>Shows where the scene is.</summary>
    /// <param name="second">Its second, or null before it begins.</param>
    /// <param name="state">What it does.</param>
    /// <param name="speed">At which share of its speed.</param>
    /// <param name="transport">Has the loop.</param>
    public void Tell(double? second, string state, double speed, PreviewTransport transport)
    {
        _second.Text = second is { } now ? $"{Write(now)} s" : "";
        _state.Text = state;
        _speed.Text = ScenePreview.Format($"{speed:0.##}x");
        _loop.Text = transport switch
        {
            { Loop: { To: { } to } loop } => $"loop {Write(loop.From)}-{Write(to)} s",
            { Loop: { } loop } => $"loop {Write(loop.From)} s-end",
            { FirstEnd: { } first } => $"loop {Write(first)} s-?",
            _ => "",
        };
    }

    /// <summary>Writes a second so that <c>picture</c> with this number shows the same step. Rounded up it would be the next one.</summary>
    public static string Write(double second) => ScenePreview.Format($"{Math.Floor((second * 100) + 1e-4) / 100:0.00}");
}
