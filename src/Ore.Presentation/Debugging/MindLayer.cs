// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text;
using Ore.AI.Decisions;
using Ore.AI.Moods;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Presentation.Debugging;

/// <summary>Why the one who is selected does what they do: their order, and what each choice of their brain says now, up to the one that wins, with the enemies
/// that it has scored and the abilities that it has weighed, and their moods. A line goes to whom they attack.</summary>
/// <remarks>It asks the choices again after each step, which the profiler counts as thinking.</remarks>
/// <param name="brains">The choices of the game.</param>
public sealed class MindLayer(Brains brains) : DebugLayer("mind")
{
    private static readonly Vector3 OverHead = new(0, 2.6f, 0), Middle = new(0, 1, 0);
    private static readonly DebugColor Own = new(1, 0.9f, 0.6f), Given = new(0.6f, 0.8f, 1), Attack = new(1, 0.3f, 0.2f);

    private readonly Brains _brains = brains;

    /// <inheritdoc/>
    public override void Draw(WorldView world, in DebugFocus focus, DebugDrawing drawing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(drawing);
        EntityId selected = focus.Selected;
        if (!world.Exists(selected) || _brains.Explain(world, selected) is not { } report)
        {
            return;
        }
        Vector3 at = world.GetPlace(selected).Position;
        if (_brains.FindTarget(world, selected) is var target && target != default && world.Exists(target) && world.TryGetPlace(target, out _))
        {
            drawing.Line(at + Middle, world.GetPlace(target).Position + Middle, Attack);
        }
        StringBuilder text = new(report.Present is { } present ? Describe(present) : "no order");
        if (report.Present is not null && !report.IsOwn)
        {
            text.Append(", not of its own");
        }
        foreach (ChoiceAnswer answer in report.Answers)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n{answer.Choice.GetType().Name}: {(answer.Order is { } order ? Describe(order) : answer.Why ?? "rests")}");
            foreach (EnemyAnswer enemy in answer.Enemies)
            {
                string score = enemy.IsLeftOut ? "left out by 'only'"
                    : string.Create(CultureInfo.InvariantCulture, $"{enemy.Score:0.##} ({string.Join(", ", enemy.Parts.Select(static part => string.Create(CultureInfo.InvariantCulture, $"{part.Name} {part.Score:0.##}")))})");
                text.Append(CultureInfo.InvariantCulture, $"\n  {NameOf(world, enemy.Who)}: {score}");
            }
            foreach (AbilityAnswer ability in answer.Abilities)
            {
                string whom = ability.Target == default ? "" : $" at {NameOf(world, ability.Target)}";
                string result = ability.Why?.Reason ?? ability.Worth.Weight.ToString("0.##", CultureInfo.InvariantCulture);
                text.Append(CultureInfo.InvariantCulture, $"\n  {ability.Ability}{whom}: {result}");
            }
        }
        List<PresentMood> moods = [];
        GameMoods.Find(world, selected, moods);
        foreach (PresentMood mood in moods)
        {
            string towards = mood.Source == default ? "" : $" towards {NameOf(world, mood.Source)}";
            text.Append(CultureInfo.InvariantCulture, $"\n{mood.Definition.Id}: {mood.Level:0.#}, stage {mood.Stage}{towards}");
        }
        drawing.Text(at + OverHead, text.ToString(), report.Present is not null && !report.IsOwn ? Given : Own);
    }

    private static string Describe(RuleParameters order) => order is UseAbility use ? $"uses {use.Ability.Definition.Id}" : order.GetType().Name;
}
