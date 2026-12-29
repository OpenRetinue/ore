// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Things.Timing;
using Ore.Simulation.Triggers;

namespace Ore.Simulation.Setup;

/// <summary>What a game is made of, from the first part that it adds until it is built. A part is an extension method on this, such as
/// <c>AddEntities</c>: it declares its rules, and adds its folder, names and commands.</summary>
/// <remarks>The order of the parts does not matter, unless one needs what another returns. Content can be read only once the game is built.
/// </remarks>
public sealed class GameSetup
{
    private readonly ContentCatalog _factContent;
    private readonly DefinitionCatalog<FactDefinition> _facts;
    private readonly List<Func<IEnumerable<ContentProblem>>> _lastSteps = [];
    private readonly List<Action> _firstSteps = [];
    private TellOperation<Signal>? _signals;
    private StateKind<DueTurn>? _dueTurn;
    private bool _isBuilt;

    /// <param name="files">The files of the content.</param>
    /// <param name="factFolder">The folder of the facts, which may be empty.</param>
    public GameSetup(IContentFiles files, string factFolder = "facts")
    {
        Content = new ContentCatalog(files);
        Content.AddConverter(new Vector3JsonConverter());
        Content.AddConverter(new QuaternionJsonConverter());
        _factContent = new ContentCatalog(files);
        _facts = _factContent.AddDefinitions<FactDefinition>(factFolder, optional: true, check: Facts.FindFaults);
        Files = files;
        Commands = new GameCommands(Facts);
        FactCommands.AddSetFact(Commands, Facts);
        Rules.AddFacts(Facts);
    }

    /// <summary>The files that the content is read from.</summary>
    public IContentFiles Files { get; }

    /// <summary>With what a save of this game is made. The versions are those given to <see cref="ContentSources"/>.</summary>
    public SaveHead Head => new(SaveHead.EngineVersion, Files is ContentSources sources ? sources.All : [new ContentSource()]);

    /// <summary>The content, without the facts.</summary>
    public ContentCatalog Content { get; }

    /// <summary>The rules, states and operations of the game. Declare them before it is built.</summary>
    public RuleSchemaBuilder Rules { get; } = new();

    /// <summary>What conditions can read. The facts of the content are added when the game is built.</summary>
    public FactNames Facts { get; } = new();

    /// <summary>The commands that content can give. A game adds its own before it is built.</summary>
    public GameCommands Commands { get; }

    /// <summary>The reasons that the game tells a player, as the kinds of refusal. When it is given, a <see cref="UseNeed"/> with another reason is a problem when content
    /// loads, whether a thing, an ability, an item or a rank has it.</summary>
    public IReadOnlySet<DefinitionId>? Reasons { get; set; }

    /// <summary>Lets a thing give a <see cref="Signal"/>. All parts of a game share it, and it is declared when one first asks for it.
    /// </summary>
    /// <exception cref="ArgumentException">The game has declared another one with <see cref="SignalRules.AddSignals"/>.</exception>
    public TellOperation<Signal> Signals => _signals ??= Rules.AddSignals();

    internal LoadReport? Report { get; private set; }

    internal EntityDefinitions? Entities { get; set; }

    internal GameAttributes? Attributes { get; set; }

    internal GameAmounts? Amounts { get; set; }

    internal DefinitionCatalog<SkeletonDefinition>? Skeletons { get; set; }

    internal Spawners? Spawners { get; set; }

    internal RegionMap? Regions { get; set; }

    internal Abilities.Abilities? Abilities { get; set; }

    internal Levels? Levels { get; set; }

    internal DefinitionCatalog<PlacedThing>? PlacedThings { get; set; }

    internal TurnCycleOperation? Turn { get; set; }

    /// <summary>Whether something is a thing of a level that has a cycle from the start.</summary>
    internal bool HasCycleOfLevel(WorldView world, EntityId thing) =>
        Levels is { } levels && world.TryGetName(thing, out DefinitionId name) && levels.Find(name) is { } placed && levels.HasRule<Cycle>(placed);

    /// <summary>What was started or stopped while it was away.</summary>
    internal StateKind<DueTurn> DueTurn => _dueTurn ??= Rules.States.AddState(
        "things:due-turn", 1, ThingForms.Default.DueTurn, isLasting: true, lastsAs: static (world, thing, due) => TurnCycleOperation.HasCycle(world, thing) ? null : due with { By = null });

    internal Hands? Hands { get; set; }

    internal Equipment? Equipment { get; set; }

    // speaker.mood would mean two things.
    private IEnumerable<ContentProblem> FindSourcesWithRoleNames() =>
        Files is not ContentSources sources ? []
            : sources.Names.Where(Facts.IsRole).Select(static name => new ContentProblem
            {
                Path = name,
                Code = ContentErrors.Invalid,
                Message = $"The mod '{name}' has the name of a role. Call it something else.",
            });

    /// <summary>Adds something to do before anything is read, once the game has added all its parts.</summary>
    internal void AddFirstStep(Action step)
    {
        CheckThatOpen();
        _firstSteps.Add(step);
    }

    /// <summary>Adds something to do when all content is loaded and nothing is wrong with it, such as compiling texts that name definitions.
    /// </summary>
    /// <param name="step">Does it, and gives what is wrong.</param>
    /// <exception cref="InvalidOperationException">The game is already built.</exception>
    public void AddLastStep(Func<IEnumerable<ContentProblem>> step)
    {
        ArgumentNullException.ThrowIfNull(step);
        CheckThatOpen();
        _lastSteps.Add(step);
    }

    /// <summary>Loads and checks all content. Nothing can be added after it, also if something is wrong: a game that tries again makes a new
    /// setup.</summary>
    /// <param name="schema">The rules, for a <see cref="World"/>.</param>
    /// <param name="problems">Everything that is wrong with the content. If it is the facts, only that, since whatever reads them would be
    /// wrong too.</param>
    /// <param name="progress">Is told how far it is, on the thread that builds. A problem leaves out the later stages, but what was read with one is
    /// still resolved.</param>
    /// <returns>Whether the game can run.</returns>
    /// <exception cref="InvalidOperationException">The game is already built, or two parts read the same kind of definition.</exception>
    /// <exception cref="ArgumentException">Two names of the game are the same, or the parameters of a rule could not be saved without loss.
    /// </exception>
    public bool TryBuild([NotNullWhen(true)] out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems, IProgress<LoadProgress>? progress = null)
    {
        CheckThatOpen();
        LoadReport? report = Report = progress is null ? null : new LoadReport(progress);
        report?.Begin(LoadStage.Prepare, 1);
        foreach (Action step in _firstSteps)
        {
            step();
        }
        if (Reasons is { } reasons)
        {
            AddLastStep(() => Content.FindAll<UseNeed>().Where(one => !reasons.Contains(one.Value.Reason))
                .Select(static one => one.Problem($"'{one.Value.Reason}' is not a reason that the game tells.")));
        }
        _isBuilt = true;
        schema = null;
        problems = [.. FindSourcesWithRoleNames(), .. _factContent.Load()];
        if (problems.Count > 0)
        {
            return false;
        }
        Facts.Close(_facts.All);
        Commands.Close();
        foreach (JsonConverter converter in Facts.CreateConverters())
        {
            Content.AddConverter(converter);
        }
        Content.AddVariants(typeof(RuleParameters), Rules.CreateVariants());
        RuleSchema built = Rules.Build(Content.Reader, Content);
        report?.Tell(1, "facts and rules");
        problems = Content.LoadWith(report);
        int parts = _lastSteps.Count + 1;
        if (problems.Count == 0)
        {
            report?.Begin(LoadStage.Finish, parts);
            List<ContentProblem> found = [];
            for (int index = 0; index < _lastSteps.Count; index++)
            {
                using (report?.Enter(_lastSteps[index].Method.Module.Assembly))
                {
                    found.AddRange(_lastSteps[index]());
                }
                report?.Tell(index + 1, NameOf(_lastSteps[index]));
            }
            // Those who inherit a fault have it too.
            problems = [.. found.Distinct()];
        }
        if (problems.Count == 0)
        {
            problems =
            [
                .. Commands.ResolveFormulas(Content),
                .. Commands.FindUnknown().Select(message => new ContentProblem
                {
                    Path = "commands",
                    Code = ContentErrors.UnknownDefinition,
                    Message = message,
                }),
            ];
        }
        Content.ForgetFound();
        schema = problems.Count == 0 ? built : null;
        if (schema is not null)
        {
            report?.Tell(parts, "commands");
        }
        return schema is not null;
    }

    // A lambda is in a class that the compiler makes inside the one where it is written.
    private static string NameOf(Func<IEnumerable<ContentProblem>> step)
    {
        Type type = step.Method.DeclaringType!;
        while (type is { DeclaringType: { } around } && type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
        {
            type = around;
        }
        return type.Name;
    }

    private void CheckThatOpen()
    {
        if (_isBuilt)
        {
            throw new InvalidOperationException("The game is already built.");
        }
    }
}
