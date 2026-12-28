// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;

namespace Ore.Dialogue.Tests;

/// <summary>Talks written as code, which is run again from the start of its node for each step.</summary>
internal sealed class TestScript : IScript
{
    public Dictionary<string, Action<Teller>> Nodes { get; } = [];

    public Dictionary<string, ConversationSettings> Settings { get; } = [];

    public ConversationSettings? Find(string node) => Nodes.ContainsKey(node) ? Settings.GetValueOrDefault(node, new()) : null;

    public ScriptStep Run(ScriptPlace place, IScriptWorld world)
    {
        Teller teller = new(place.Log, world);
        ScriptPause pause = new EndPause();
        try
        {
            Nodes.GetValueOrDefault(place.Node, _ => throw new ScriptChangedException("gone"))(teller);
        }
        catch (PauseException reached)
        {
            pause = reached.Pause;
        }
        return new ScriptStep(place with { Log = teller.Log }, pause);
    }

    private sealed class PauseException(ScriptPause pause) : Exception
    {
        public ScriptPause Pause { get; } = pause;
    }

    internal sealed class Teller(IReadOnlyList<string> log, IScriptWorld world)
    {
        private readonly int _known = log.Count;
        private int _at;

        public List<string> Log { get; } = [.. log];

        public void Say(string text, string? speaker = null) => Wait("say " + text, new LinePause(Line(text, speaker)));

        public void Do(string name, params string[] arguments) => Wait("do " + name, new CommandPause(name, arguments));

        public int Ask(params (string Text, bool IsOpen)[] answers) => int.Parse(
            Wait("ask", new ChoicePause(null, [.. answers.Select(one => new ScriptAnswer(Line(one.Text, null), one.IsOpen, one.IsOpen ? null : "closed"))])),
            CultureInfo.InvariantCulture);

        public float Read(string name) => float.Parse(Note("read " + name, () => world.Read(name)), CultureInfo.InvariantCulture);

        public void Set(string name, float value) => Note("set " + name, () =>
        {
            world.SetFact(name, value);
            return 0;
        });

        public bool Once(string name) => Note("once " + name, () =>
        {
            float before = world.GetCount(name);
            world.SetCount(name, before + 1);
            return before;
        }) == "0";

        private static ScriptLine Line(string text, string? speaker) => new(text, speaker, text, []);

        private string Note(string what, Func<float> get)
        {
            if (_at < _known)
            {
                Expect(what);
                return Log[_at++];
            }
            Log.Add(what);
            Log.Add(get().ToString(CultureInfo.InvariantCulture));
            _at += 2;
            return Log[^1];
        }

        private string Wait(string what, ScriptPause pause)
        {
            if (_at < _known)
            {
                Expect(what);
            }
            else
            {
                Log.Add(what);
                _at++;
            }
            return _at < _known ? Log[_at++] : throw new PauseException(pause);
        }

        private void Expect(string what)
        {
            if (Log[_at++] != what)
            {
                throw new ScriptChangedException(what);
            }
        }
    }
}
