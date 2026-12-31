// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Dialogue.YarnSpinner.Compiler;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Dialogue.YarnSpinner.Tests;

[TestClass]
public sealed class YarnTalksTests
{
    private static readonly FactNames Names = new(
        [
            new(new("met"), FactType.Flag),
            new(new("bolts"), FactType.Number),
            new(new("noon"), FactType.Number) { KeptBy = "the clock" },
            new(new("mood"), FactType.Choice, ["calm", "angry"], of: FactOwner.Actor),
        ],
        ["speaker", "listener", "thief"],
        [new GameName("hour", FormulaType.Number, _ => 12)],
        [GameFunction.Of<Item>("holds", FormulaType.Flag, (_, _) => 1), GameFunction.Of<Item>("worn", FormulaType.Flag, (_, _) => 1, static _ => "nobody can wear it"),
            GameFunction.Of<Item, Item>("between", FormulaType.Number, (_, _, _) => 1, static (first, second) => first == second ? "it is the same" : null)]);

    private readonly MemoryContentFiles _files = new();
    private readonly PlainWorld _world = new();

    [TestMethod]
    public void FolderWithoutTalksIsAProblem()
    {
        ContentProblem problem = Assert.ContainsSingle(Compile(out _));

        Assert.AreEqual("CONTENT-MISSING", problem.Code.Value);
        Assert.AreEqual("talks", problem.Path);
    }

    [TestMethod]
    [DataRow("One: Hi. #line:a\n<<if $met>>", "YARN-SYNTAX", 6)]
    [DataRow("One: Hi. #line:a\n<<jump Nowhere>>", "YARN-SYNTAX", 5)]
    [DataRow("<<set $met = 3>>", "YARN-SYNTAX", 4)]
    [DataRow("\n<<if $listener_mood == .hungry>>\n<<endif>>", "YARN-SYNTAX", 5)]
    [DataRow("One: [wave]Hi. #line:a", "YARN-SYNTAX", 4)]
    [DataRow("One: Hi.", "YARN-MISSING-ID", 4)]
    [DataRow("-> Hi\n-> Ho #line:b", "YARN-MISSING-ID", 4)]
    [DataRow("One: Hi. #line:a\n<<once>>\nOne: Ho. #line:b\n<<endonce>>", "YARN-MISSING-ID", 5)]
    [DataRow("<<if $mett>>\n<<endif>>", "YARN-NAME", 4)]
    [DataRow("<<if $owner_mood == .angry>>\n<<endif>>", "YARN-NAME", 4)]
    [DataRow("\n<<declare $mine = 1>>", "YARN-NAME", 5)]
    [DataRow("\n<<set $hour = 3>>", "YARN-NAME", 5)]
    [DataRow("\n<<set $noon = 3>>", "YARN-NAME", 5)]
    [DataRow("<<if hold(\"key\")>>\n<<endif>>", "YARN-NAME", 4)]
    [DataRow("<<if is_here(\"cook\")>>\n<<endif>>", "YARN-NAME", 4)]
    [DataRow("<<if visited(\"Fin\")>>\n<<endif>>", "YARN-NAME", 4)]
    [DataRow("\n<<if visited_count(\"Fin\") > 1>>\n<<endif>>", "YARN-NAME", 5)]
    [DataRow("\n\n<<if holds(\"sword\")>>\n<<endif>>", "CONTENT-UNKNOWN-DEFINITION", 6)]
    [DataRow("<<if between(\"key\", \"sword\") > 1>>\n<<endif>>", "CONTENT-UNKNOWN-DEFINITION", 4)]
    [DataRow("<<if between(\"sword\", \"key\") > 1>>\n<<endif>>", "CONTENT-UNKNOWN-DEFINITION", 4)]
    [DataRow("<<if worn(\"key\")>>\n<<endif>>", "CONTENT-INVALID", 4)]
    [DataRow("<<if between(\"key\", \"key\") > 1>>\n<<endif>>", "CONTENT-INVALID", 4)]
    [DataRow("<<paay 3>>", "YARN-COMMAND", 4)]
    [DataRow("\n<<pay much>>", "YARN-COMMAND", 5)]
    [DataRow("<<pay {$bolts} 3>>", "YARN-COMMAND", 4)]
    public void ProblemNamesTheFileAndTheLineOfAnEditor(string text, string code, int line)
    {
        _files["talks/fine.yarn"] = "title: Fine\n---\nOne: Hi. #line:fine\n===\n";
        _files["talks/wrong.yarn"] = $"title: Wrong\ntags: one\n---\n{text}\n===\n";

        ContentProblem problem = Assert.ContainsSingle(Compile(out _));

        Assert.AreEqual(code, problem.Code.Value);
        Assert.AreEqual("talks/wrong.yarn", problem.Path);
        Assert.AreEqual(line, problem.Line, problem.ToString());
    }

    [TestMethod]
    [DataRow("stops_world: yes", 2)]
    [DataRow("tags: one\nseconds_per_line: 0", 3)]
    [DataRow("when: once", 2)]
    [DataRow("gathers: thief", 2)]
    public void HeaderThatDoesNotFitIsAProblem(string header, int line)
    {
        _files["talks/wrong.yarn"] = $"title: Wrong\n{header}\n---\nOne: Hi. #line:a\n===\n";

        Assert.AreEqual(line, Assert.ContainsSingle(Compile(out _)).Line);
    }

    [TestMethod]
    public void NodeOfAModHasItsNameInFrontAndNoTwoAreTheSameInYarn()
    {
        MemoryContentFiles mod = new();
        MemoryContentFiles other = new();
        ContentSources files = new ContentSources(_files).Add("my_mod", mod).Add("my", other);
        _files["talks/a.yarn"] = "title: Shop\n---\nOne: Hi. #line:a\n<<jump my_mod_Shop>>\n===\n";
        mod["talks/a.yarn"] = "title: my_mod_Shop\n---\nOne: Ho. #line:b\n===\ntitle: my_mod_Bar\nwhen: always\n---\nOne: Ha. #line:c\n===\n";
        Assert.IsEmpty(Compile(out YarnTalks? talks, files));
        using MemoryStream file = new();
        talks!.Write(file);
        file.Position = 0;
        YarnScript script = new(YarnTalks.Read(file), Names);
        ScriptStep step = Next(script, script.Run(new ScriptPlace("Shop", []), _world));
        Assert.AreEqual(("Ho.", "my_mod:Shop"), (TextOf(step), step.Place.Node));
        Assert.AreEqual("Ho.", TextOf(script.Run(step.Place, _world)));
        Assert.IsNotNull(script.Find("my_mod:Bar"));
        Assert.IsNull(script.Find("my_mod_Shop"));

        foreach (string header in (string[])["", "when: always\n"])
        {
            other["talks/b.yarn"] = $"title: my_mod_Bar\n{header}---\nOne: He. #line:d\n===\n";
            mod["talks/a.yarn"] = $"title: my_mod_Bar\n{header}---\nOne: Ha. #line:c\n===\ntitle: my_mod_Shop\n---\nOne: Ho. #line:b\n===\n";
            ContentProblem twice = Assert.ContainsSingle(Compile(out _, files));
            Assert.Contains("talks/", twice.Message);
            Assert.AreNotEqual(twice.Path, twice.Message.Split('\'')[1]);
        }
        other["talks/b.yarn"] = "title: Bar\n---\nOne: He. #line:d\n===\n";
        Assert.AreEqual(("my:talks/b.yarn", 1), Assert.ContainsSingle(Compile(out _, files)) is var problem ? (problem.Path, problem.Line) : default);
    }

    [TestMethod]
    public void AHeaderHasThePartyGather()
    {
        _files["talks/a.yarn"] = "title: A\ngathers: party\n---\nOne: Hi. #line:a\n===\n";

        Assert.IsEmpty(Compile(out YarnTalks? talks));

        Assert.IsTrue(talks!.Nodes["A"].GathersParty);
    }

    [TestMethod]
    public void NodesOfAGroupBehaveAlike()
    {
        _files["talks/a.yarn"] = """
            title: A
            when: always
            stops_world: true
            ---
            One: Hi. #line:a
            ===
            title: A
            when: $met
            ---
            One: Ho. #line:b
            ===
            """;

        Assert.AreEqual(7, Assert.ContainsSingle(Compile(out _)).Line);
    }

    [TestMethod]
    [DataRow("", "")]
    [DataRow("", "// Later.\n")]
    [DataRow("when: always\n", "")]
    public void NodeWithoutContentIsAProblem(string header, string text)
    {
        string before = $"title: A\n{header}---\nOne: Hi. #line:a\n===\ntitle: {(header.Length > 0 ? "A" : "B")}\n{header}---\n";
        _files["talks/a.yarn"] = before + text + "===\n";
        Assert.AreEqual(header.Length > 0 ? 6 : 5, Assert.ContainsSingle(Compile(out _)).Line);

        _files["talks/a.yarn"] = before + "<<return>>\n===\n";
        Assert.IsEmpty(Compile(out _));
    }

    [TestMethod]
    [DataRow("<<jump A>>")]
    [DataRow("<<detour A>>")]
    [DataRow("<<jump B>>")]
    [DataRow("<<detour B>>\n<<jump A>>")]
    public void CircleWithoutAPauseIsAnError(string text)
    {
        YarnScript script = Load($"title: A\n---\nOne: Hi. #line:a\n<<jump C>>\n===\ntitle: C\n---\n{text.Replace('A', 'C')}\n===\n"
            + "title: B\n---\n<<if $met>>\n<<else>>\n<<jump C>>\n<<endif>>\n===\n");
        ScriptStep step = script.Run(new ScriptPlace("A", []), _world);

        Assert.ThrowsExactly<InvalidOperationException>(() => Next(script, step));
    }

    [TestMethod]
    public void CircleWithAPauseGoesOnForAsLongAsThePlayerLikes()
    {
        YarnScript script = Load("title: A\n---\n<<detour B>>\n===\ntitle: B\n---\nOne: Hi. #line:b\n<<jump B>>\n===\n");
        string[] log = [.. Enumerable.Repeat<string[]>(["line line:b", ScriptPlace.WentOn], 20_000).SelectMany(pair => pair)];

        Assert.AreEqual("Hi.", TextOf(script.Run(new ScriptPlace("A", log), _world)));
    }

    [TestMethod]
    public void ChoiceWithoutAnOpenAnswerIsLeftOut()
    {
        YarnScript script = Load("title: A\n---\nOne: Hi. #line:a\n-> Yes <<if $met>> #line:b\n    One: Yes. #line:c\nOne: Bye. #line:d\n===\n");

        ScriptStep step = Next(script, script.Run(new ScriptPlace("A", []), _world));

        Assert.AreEqual("Bye.", TextOf(step));
        Assert.IsInstanceOfType<EndPause>(Next(script, step).Pause);
    }

    [TestMethod]
    public void LineBeforeAChoiceThatIsLeftOutIsNotShownAtTheNext()
    {
        YarnScript script = Load(
            "title: A\n---\nOne: Hi. #line:a\n-> Yes <<if $met>> #line:b\n    One: Yes. #line:c\n<<set $bolts = 1>>\n-> No #line:d\n    One: No. #line:e\n===\n");

        ScriptStep step = Next(script, script.Run(new ScriptPlace("A", []), _world));

        Assert.IsNull(((ChoicePause)step.Pause).Line);
    }

    [TestMethod]
    public void AFunctionOfTwoIdsGetsBoth()
    {
        YarnScript script = Load("title: A\n---\nOne: {between(\"key\", \"k\" + \"e\")} #line:a\n===\n");

        Assert.AreEqual("23", TextOf(script.Run(new ScriptPlace("A", []), _world)));
    }

    [TestMethod]
    public void NamesOfTheOwnerMayBeTheSameInYarnAndOthersMayNot()
    {
        FactNames names = new(
            [new(new("mood"), FactType.Number, of: FactOwner.Actor), new(new("owner_mood"), FactType.Number)],
            ["speaker"],
            functions: [GameFunction.Of<Item>("speaker_holds", FormulaType.Flag, (_, _) => 1)]);
        _files["talks/a.yarn"] = "title: A\n---\nOne: {$owner_mood} #line:a\n===\n";
        Assert.IsEmpty(Compile(out YarnTalks? talks, names: names));
        Assert.AreEqual("0", TextOf(new YarnScript(talks!, names).Run(new ScriptPlace("A", []), _world)));

        names = new([], ["speaker"], functions: [
            GameFunction.Of<Item>("speaker_holds", FormulaType.Flag, (_, _) => 1), GameFunction.Of<Item>("speaker.holds", FormulaType.Flag, (_, _) => 1)]);
        _files["talks/a.yarn"] = "title: A\n---\nOne: Hi. #line:a\n===\n";
        Assert.AreEqual("YARN-NAME", Assert.ContainsSingle(Compile(out _, names: names)).Code.Value);
    }

    [TestMethod]
    public void LogBeginsAnewAtEachNodeThatNothingLeadsBackFrom()
    {
        YarnScript script = Load("""
            title: A
            ---
            One: a1 #line:a1
            <<detour B>>
            One: a2 #line:a2
            <<jump C>>
            ===
            title: B
            ---
            One: b #line:b
            ===
            title: C
            ---
            One: c #line:c
            ===
            """);

        List<string> seen = [];
        ScriptStep step = script.Run(new ScriptPlace("A", []), _world);
        while (step.Pause is LinePause line)
        {
            seen.Add($"{line.Line.Text} {step.Place.Node} {step.Place.Log.Count}");
            step = Next(script, step);
        }

        Assert.AreSequenceEqual(["a1 A 1", "b A 3", "a2 A 5", "c C 1"], seen);
        Assert.IsInstanceOfType<EndPause>(step.Pause);
    }

    [TestMethod]
    public void ChangedTextIsNoticedAndChangedWordsAreNot()
    {
        const string Text = "title: A\n---\n<<set $bolts = $bolts + 2>>\nOne: one #line:a\nOne: {$bolts} bolts #line:b\n===\n";
        YarnScript script = Load(Text);
        ScriptStep step = Next(script, script.Run(new ScriptPlace("A", []), _world));
        Assert.AreEqual(2, _world.Facts["bolts"]);

        Assert.AreEqual("2 nuts", TextOf(Load(Text.Replace("bolts #", "nuts #", StringComparison.Ordinal)).Run(step.Place, _world)));
        Assert.AreEqual(2, _world.Facts["bolts"]);
        foreach ((string from, string to) in ((string, string)[])[
            ("One: one #line:a\n", ""), ("$bolts + 2", "$bolts + 3"), ("title: A", "title: B"), ("One: {", "<<if $met>>\n<<endif>>\nOne: {")])
        {
            YarnScript changed = Load(Text.Replace(from, to, StringComparison.Ordinal));
            Assert.ThrowsExactly<ScriptChangedException>(() => changed.Run(step.Place, _world), from);
        }
    }

    [TestMethod]
    public void TextsAreShownInAnotherLanguage()
    {
        YarnScript script = Load("title: A\n---\nSmith: Give me {$bolts} bolts. #line:a #sad\nSmith: Now. #line:b\n===\n");
        _world.Facts["bolts"] = 1;
        script.Translate("de", new Dictionary<string, string> { ["line:a"] = "Schmied: Gib mir {0} [plural value={0} one=\"Bolzen\" other=\"Bolzens\" /]." });

        ScriptStep step = script.Run(new ScriptPlace("A", []), _world);

        ScriptLine line = ((LinePause)step.Pause).Line;
        Assert.AreEqual("Gib mir 1 Bolzen.", line.Text);
        Assert.AreEqual("Schmied", line.Speaker);
        Assert.AreSequenceEqual(["sad"], line.Tags);
        Assert.AreEqual("Now.", TextOf(Next(script, step)));
    }

    [TestMethod]
    [DataRow("Ann: [color=\"ffa812\"]{$bolts} [plural value={$bolts} one=\"boat\" other=\"boats\" /][/color] at the pier.", "3 boats at the pier.", "color 0 7 color=ffa812")]
    [DataRow("Ann: Go [a]to [b x=1 y=true]the[/b] pier[/a] now [pause /]or  ", "Go to the pier now or", "a 3 11|b 6 3 x=1 y=true|pause 19 0")]
    [DataRow("[a]Ann: Hi[/a] you", "Hi you", "a 0 2")]
    [DataRow("Ann:   [a]  Hi  [/a]  ", "Hi", "a 0 2")]
    [DataRow("Ann: [a]  Hi[/a] [b]you[/b]", "Hi you", "a 0 2|b 3 3")]
    [DataRow("Ann: \xD834\xDD1E x\x0301 [a]\xD834\xDD1E x\x0301[/a] x", "\xD834\xDD1E x\x0301 \xD834\xDD1E x\x0301 x", "a 6 5")]
    [DataRow("Ann: [plural value={$bolts} one=\"boat\" other=\"boats\" /] and [a]more[/a]", "boats and more", "a 10 4")]
    [DataRow("Ann: [nomarkup][x][/nomarkup] and [a]more[/a]", "[x] and more", "a 8 4")]
    [DataRow("Ann: [a]Hi[/a] [b]you[/b] [a]there[/a]", "Hi you there", "a 0 2|b 3 3|a 7 5")]
    public void MarksAreCountedInTheTextThatIsShown(string written, string shown, string marks)
    {
        YarnScript script = Load($"title: A\n---\n{written} #line:a\n===\n");
        _world.Facts["bolts"] = 3;

        ScriptLine line = ((LinePause)script.Run(new ScriptPlace("A", []), _world).Pause).Line;

        Assert.AreEqual(shown, line.Text);
        Assert.AreEqual(marks, string.Join('|', line.Marks.Select(mark =>
            string.Join(' ', [mark.Name, $"{mark.Start}", $"{mark.Length}", .. mark.Properties.Select(one => $"{one.Key}={one.Value}")]))));
    }

    [TestMethod]
    [DataRow("pay 3", "pay|3")]
    [DataRow("  say \"two words\"  x ", "say|two words|x")]
    [DataRow("say \"a \\\"b\\\"\" \"\"", "say|a \"b\"|")]
    public void CommandIsSplitIntoWords(string text, string words) => Assert.AreEqual(words, string.Join('|', CommandText.Split(text)));

    [TestMethod]
    public void GameWithAFaultyTalkIsNotBuilt()
    {
        GameSetup setup = new(new MemoryContentFiles { ["talks/a.yarn"] = "title: A\n---\n<<sing>>\n===\n" });
        setup.AddYarnTalks();
        Assert.IsFalse(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));
        Assert.AreEqual(("talks/a.yarn", 3), (problems.Single().Path, problems.Single().Line));
    }

    private static string TextOf(ScriptStep step) => ((LinePause)step.Pause).Line.Text;

    // What a step costs is a fixed part and what each entry of the log adds, which is the work of the virtual machine and not the reading of text.
    [TestMethod]
    public void StepOfLongTalkCostsLittleForEachEntryThatIsPassedOver()
    {
        const int Lines = 300;
        const int Early = 100;
        const int Late = 500;
        _files["talks/a.yarn"] = "title: A\n---\n"
            + string.Concat(Enumerable.Range(0, Lines).Select(number => $"One: Line {number} of words that are long enough to be like a line of a talk. #line:l{number}\n"))
            + "===\n";
        Assert.IsEmpty(Compile(out YarnTalks? talks));
        YarnScript script = new(talks!, Names);
        List<ScriptStep> steps = [script.Run(new ScriptPlace("A", []), _world)];
        while (steps[^1].Pause is LinePause)
        {
            steps.Add(Next(script, steps[^1]));
        }

        Assert.IsInstanceOfType<EndPause>(steps[^1].Pause);
        Assert.HasCount(Lines + 1, steps);
        for (int number = 0; number < Lines; number++)
        {
            Assert.AreEqual($"Line {number} of words that are long enough to be like a line of a talk.", ((LinePause)steps[number].Pause).Line.Text);
            Assert.AreEqual(number, steps[number].Place.Log.Count / 2);
        }
        ScriptPlace early = steps[Early].Place;
        ScriptPlace late = steps[Late / 2].Place;
        Assert.AreEqual((Early * 2) + 1, early.Log.Count);
        Assert.AreEqual(Late + 1, late.Log.Count);
        long Spent(ScriptPlace place)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            script.Run(place with { Log = [.. place.Log, ScriptPlace.WentOn] }, _world);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Spent(late);
        Spent(early);
        long perEntry = (Spent(late) - Spent(early)) / (Late - Early);

        Assert.IsLessThan(200, perEntry, $"{perEntry} bytes for each entry");
    }

    private ScriptStep Next(YarnScript script, ScriptStep step) =>
        script.Run(step.Place with { Log = [.. step.Place.Log, ScriptPlace.WentOn] }, _world);

    private YarnScript Load(string text)
    {
        _files["talks/a.yarn"] = text;
        Assert.IsEmpty(Compile(out YarnTalks? talks));
        return new YarnScript(talks!, Names);
    }

    private List<ContentProblem> Compile(out YarnTalks? talks, IContentFiles? files = null, FactNames? names = null)
    {
        names ??= Names;
        GameCommands commands = new(names);
        commands.Add("pay", [CommandParameter.Number("gold")], PutBodies (_) => throw new NotSupportedException());
        List<ContentProblem> problems = [];
        talks = YarnCompiler.Compile(
            files ?? _files,
            "talks",
            new YarnCompilerOptions
            {
                Names = names,
                Commands = commands,
                FindDefinition = (_, id) => id.Value == "key" ? new Item(id) : null,
            },
            problems);
        return problems;
    }

    private sealed record Item(DefinitionId Id) : IDefinition;

    private sealed class PlainWorld : IScriptWorld
    {
        public Dictionary<string, float> Facts { get; } = [];

        public RandomNumbers Random => throw new NotSupportedException();

        public float Read(string name) => Facts.GetValueOrDefault(name);

        public float Ask(string name, string id, string? second = null) => second is null ? 1 : id.Length + (10 * second.Length);

        public bool IsHere(string role) => role == "thief";

        public void SetFact(string name, float value) => Facts[name] = value;

        public float GetCount(string name) => Facts.GetValueOrDefault(name);

        public void SetCount(string name, float count) => Facts[name] = count;
    }
}
