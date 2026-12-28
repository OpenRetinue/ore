// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Presentation.Scenes;

namespace Ore.Godot;

/// <summary>Puts chosen seconds of the scene into one picture, or takes a picture of one in full size.</summary>
internal sealed class LookJob(ScenePreview preview, PreviewArguments arguments, PlayedScene scene) : PreviewJob(preview, arguments, scene)
{
    private readonly PictureSheet? _sheet = arguments.Mode == PreviewMode.Look ? new(arguments.Columns) : null;
    private readonly IEnumerator<double> _seconds = arguments.FindSeconds().GetEnumerator();

    private Image? _picture;

    public override string Made => $", {Pictures} pictures{base.Made}";

    public override int Pictures => _sheet?.Count ?? (_picture is null ? 0 : 1);

    public override void Begin()
    {
        base.Begin();
        if (_sheet is not null)
        {
            Preview.AddChild(_sheet);
        }
        if (Arguments.TakesOrders)
        {
            Scene.HasOneStepPerFrame = true;
        }
        RenderingServer.FramePostDraw += TakePictures;
        _seconds.MoveNext();
        SkipToNext();
        Uncover();
    }

    public override void Update(double secondsOfFrame)
    {
        Uncover();
        base.Update(secondsOfFrame);
    }

    public override void Save(string path, Action<bool> whenSaved)
    {
        if (Pictures == 0)
        {
            whenSaved(false);
        }
        else if (_sheet is not null)
        {
            _sheet.Save(path, End);
        }
        else
        {
            End(_picture!.SavePng(path));
        }

        void End(Error error)
        {
            if (error != Error.Ok)
            {
                Preview.Fail($"{path} could not be written: {error}");
            }
            whenSaved(error == Error.Ok);
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        _sheet?.QueueFree();
        _picture?.Dispose();
    }

    protected override void LetGo()
    {
        RenderingServer.FramePostDraw -= TakePictures;
        _seconds.Dispose();
        base.LetGo();
    }

    private void Uncover() => Preview.Cover?.IsShown = !Scene.HasCome(Arguments.Seconds?[0] ?? Arguments.From);

    private void SkipToNext() => Scene.SkipTo(_seconds.Current - Arguments.Lead, isWatched: false);

    private void TakePictures()
    {
        if (Scene.Options.Host.IsFastForwarding)
        {
            return;
        }
        ScenePlayback playback = Scene.Playback;
        Image? image = null;
        while (Scene.HasCome(_seconds.Current))
        {
            double wanted = _seconds.Current, shown = Scene.Seconds!.Value;
            if (shown - wanted > 1.5 / Scene.World.TicksPerSecond)
            {
                Preview.Warn(ScenePreview.Format($"second {wanted:0.##} is shown {shown - wanted:0.##} s late. With --fixed-fps {Scene.World.TicksPerSecond} each picture has its own step"));
            }
            image ??= Preview.GetViewport().GetTexture().GetImage();
            IReadOnlyList<string> lines = playback.Describe(Scene.Options.Describe);
            _sheet?.Add(image, ScenePreview.Format($"{shown:0.00} s"), lines);
            _picture = _sheet is null ? image : null;
            NoteShown();
            GD.Print(ScenePreview.Format($"SCENE PICTURE {shown:0.00} s: {string.Join("; ", lines)}"));
            if (!_seconds.MoveNext())
            {
                Preview.Finish();
                return;
            }
            if (_sheet?.IsFull == true)
            {
                Preview.Fail($"a sheet holds no more than {_sheet.Count} pictures of these columns, so take fewer seconds");
                Preview.Finish();
                return;
            }
        }
        if (playback.IsOver || Scene.HasCome(MostSeconds))
        {
            if (Arguments.Seconds is not null && playback.Fault is null)
            {
                Preview.Fail(ScenePreview.Format($"it ends before second {_seconds.Current:0.##}"));
            }
            else
            {
                TellEnd();
            }
            Preview.Finish();
            return;
        }
        SkipToNext();
    }
}
