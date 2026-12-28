// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

namespace Ore.Godot;

/// <summary>Plays the scene from one second to another: in a window, for the movie maker or for a list. By hand both can be the same one, at which the scene then stands still.</summary>
internal sealed class PlayJob(ScenePreview preview, PreviewArguments arguments, PlayedScene scene) : PreviewJob(preview, arguments, scene)
{
    // By hand somebody waits for the lead. Its end has the usual speed, since what follows something else softly does so in frames.
    private const double SpeedOfLead = 8;
    private const double SecondsToSettle = 0.3;

    private readonly LeadRemover? _movie = arguments.Mode == PreviewMode.Record ? new LeadRemover(arguments.MoviePath) : null;
    private readonly bool _isForOneSecond = arguments.From == arguments.To;
    private bool _isNextStep;

    protected override double? SecondOfFilm => _movie?.Second;

    public override void Begin()
    {
        base.Begin();
        if (_isForOneSecond && Scene.HasCome(Arguments.From))
        {
            Scene.StandStill();
            return;
        }
        if (Arguments.Mode == PreviewMode.Preview && Arguments.To is { } end)
        {
            Scene.StopAt(end);
        }
        _isNextStep = Preview.IsByHand && Scene.HasCome(Arguments.From - (1.5 / Scene.World.TicksPerSecond));
        Scene.SkipTo(Arguments.Mode == PreviewMode.List ? Arguments.To ?? MostSeconds : Arguments.From - Arguments.Lead, isWatched: Arguments.Mode == PreviewMode.Preview);
        SetPace();
    }

    public override void Update(double secondsOfFrame)
    {
        ShowProgress(secondsOfFrame);
        base.Update(secondsOfFrame);
    }

    public override string? FindCut() => _movie?.FindCut();

    private void ShowProgress(double secondsOfFrame)
    {
        bool isPast = !Scene.Options.Host.IsFastForwarding && Scene.HasCome(Arguments.From);
        if (isPast)
        {
            NoteShown();
        }
        _movie?.Follow(isPast, secondsOfFrame);
        bool isOver = Scene.Playback.IsOver || Scene.HasCome(Arguments.To ?? MostSeconds);
        Preview.Cover?.IsShown = !isPast && !_isNextStep && !(isOver && Preview.IsByHand);
        if (isOver)
        {
            TellEnd();
            Preview.Finish();
            return;
        }
        SetPace();
    }

    private void SetPace()
    {
        bool isNear = _isNextStep || Scene.IsNear(Arguments.From - SecondsToSettle);
        Scene.WatchedShare = Scene.HasCome(Arguments.From) ? Preview.WatchedSpeed : Preview.IsByHand && !isNear && !Scene.Options.Host.IsFastForwarding ? SpeedOfLead : 1;
        if (Arguments.Mode == PreviewMode.Preview && Arguments.To is { } end && Scene.IsNear(end - SecondsToSettle))
        {
            // It is to stand still after a frame of that step alone.
            (Scene.HasOneStepPerFrame, Scene.HasOneFramePerStep) = (true, Preview.IsByHand);
        }
    }
}
