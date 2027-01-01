// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;

namespace Ore.Godot;

/// <summary>Lays small pictures side by side, each with its second and lines of text below it, and saves them as one.</summary>
internal sealed partial class PictureSheet : SubViewport
{
    // A texture is at most 16384 pixels high, and a graphics card may hold little more than this.
    private const int MostRows = 40;
    private const int MostPictures = 120;

    private const int WidthOfPicture = 480;
    private const int Margin = 8;

    // The grid has its size in the frame after its texts, and is drawn in the next.
    private const int FramesToDraw = 3;

    private readonly GridContainer _grid;
    private Action? _whenDrawn;
    private int _framesLeft;

    public PictureSheet(int columns)
    {
        _grid = new GridContainer { Columns = columns, Position = new Vector2(Margin, Margin) };
        _grid.AddThemeConstantOverride("h_separation", Margin);
        _grid.AddThemeConstantOverride("v_separation", 2 * Margin);
        AddChild(_grid);
        ProcessMode = ProcessModeEnum.Always;
        RenderTargetUpdateMode = UpdateMode.Disabled;
    }

    public int Count { get; private set; }

    public bool IsFull => Count >= Math.Min(MostPictures, MostRows * _grid.Columns);

    public void Add(Image picture, string title, IReadOnlyList<string> lines)
    {
        using Image small = (Image)picture.Duplicate();
        small.Resize(WidthOfPicture, Math.Max(1, WidthOfPicture * picture.GetHeight() / picture.GetWidth()), Image.Interpolation.Lanczos);
        using ImageTexture texture = ImageTexture.CreateFromImage(small);
        VBoxContainer cell = new();
        cell.AddChild(new TextureRect { Texture = texture });
        cell.AddChild(MakeLabel(title, fontSize: 18));
        cell.AddChild(MakeLabel(string.Join('\n', lines), fontSize: 13));
        _grid.AddChild(cell);
        Count++;
    }

    /// <summary>Draws and saves the sheet, which takes some frames.</summary>
    /// <param name="path">A .png file.</param>
    /// <param name="whenSaved">Gets what came of it.</param>
    public void Save(string path, Action<Error> whenSaved)
    {
        RenderTargetUpdateMode = UpdateMode.Always;
        _framesLeft = FramesToDraw;
        _whenDrawn = () =>
        {
            using Image sheet = GetTexture().GetImage();
            whenSaved(sheet.SavePng(path));
        };
        SetProcess(true);
    }

    // Godot turns it on as the node enters the tree.
    public override void _Ready() => SetProcess(false);

    public override void _Process(double delta)
    {
        Vector2 size = _grid.GetCombinedMinimumSize();
        Size = new Vector2I((int)size.X + (2 * Margin), (int)size.Y + (2 * Margin));
        if (_framesLeft-- == 0)
        {
            SetProcess(false);
            _whenDrawn!();
        }
    }

    private static Label MakeLabel(string text, int fontSize)
    {
        Label label = new() { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(WidthOfPicture, 0) };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }
}
