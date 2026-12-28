// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Facts;

namespace Ore.Dialogue.YarnSpinner;

/// <summary>Plays talks that are written in Yarn.</summary>
public sealed class YarnScript : IScript
{
    private readonly FactNames _names;
    private YarnTalks? _talks;

    /// <summary>A script without talks yet. A game that is being set up gives it to its rules, and loads the talks in the last step.</summary>
    /// <param name="names">The names that the talks are compiled with.</param>
    public YarnScript(FactNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        _names = names;
    }

    /// <param name="talks">The talks.</param>
    /// <param name="names">The names that they were compiled with.</param>
    /// <exception cref="ArgumentException">Two names are the same in Yarn.</exception>
    public YarnScript(YarnTalks talks, FactNames names)
        : this(names) => Load(talks);

    /// <summary>The language of the texts, which decides how words are counted.</summary>
    public string Language { get; private set; } = "en";

    internal Dictionary<string, FormulaVariable> Names { get; private set; } = [];

    internal Dictionary<string, FormulaFunction> Functions { get; private set; } = [];

    private YarnTalks Talks => _talks ?? throw new InvalidOperationException("The talks are not loaded yet.");

    internal IReadOnlyDictionary<string, string> Translations { get; private set; } = new Dictionary<string, string>();

    /// <summary>The name in Yarn of one in a condition. Yarn has no dots in names, so <c>speaker.mood</c> is <c>$speaker_mood</c>.</summary>
    public static string NameInYarn(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return "$" + name.Replace('.', '_');
    }

    /// <summary>The function in Yarn of one in a condition. <c>speaker.has_mark</c> is <c>speaker_has_mark</c>.</summary>
    public static string FunctionInYarn(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Replace('.', '_');
    }

    /// <summary>The names with a value that a talk can read. Those of the owner are not among them, since a talk has none.</summary>
    public static IEnumerable<FormulaVariable> VariablesIn(FactNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return names.Variables.Where(one => names.RoleOf(one.Name) != FactNames.Owner);
    }

    /// <summary>The functions that a talk can ask.</summary>
    public static IEnumerable<FormulaFunction> FunctionsIn(FactNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return names.Functions.Where(one =>
            names.RoleOfFunction(one.Name) is not { } role || (role != FactNames.Owner && names.Roles.Contains(role)));
    }

    /// <summary>Takes the talks, once all names are known.</summary>
    /// <exception cref="ArgumentException">Two names are the same in Yarn.</exception>
    public void Load(YarnTalks talks)
    {
        ArgumentNullException.ThrowIfNull(talks);
        Names = VariablesIn(_names).ToDictionary(name => NameInYarn(name.Name), StringComparer.Ordinal);
        Functions = FunctionsIn(_names).ToDictionary(function => FunctionInYarn(function.Name), StringComparer.Ordinal);
        _talks = talks;
    }

    /// <summary>Shows the texts in another language, also in talks that have begun. One without a translation stays as it was written.</summary>
    /// <param name="language">Its code, such as <c>de</c>.</param>
    /// <param name="texts">The texts by the ids of the lines.</param>
    public void Translate(string language, IReadOnlyDictionary<string, string> texts)
    {
        ArgumentException.ThrowIfNullOrEmpty(language);
        ArgumentNullException.ThrowIfNull(texts);
        (Language, Translations) = (language, texts);
    }

    /// <inheritdoc />
    public ConversationSettings? Find(string node) => Talks.Nodes.GetValueOrDefault(node);

    /// <inheritdoc />
    public ScriptStep Run(ScriptPlace place, IScriptWorld world)
    {
        ArgumentNullException.ThrowIfNull(place);
        ArgumentNullException.ThrowIfNull(world);
        return new YarnPlayer(this, Talks, place, world).Run();
    }
}
