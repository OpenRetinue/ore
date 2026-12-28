// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Dialogue;

/// <summary>Plays written talks. A talk is a function: from where it is and what it has heard, it gives the next pause. Nothing that runs is
/// kept, so every step of a talk does what loading a save does.</summary>
public interface IScript
{
    /// <summary>How the talk that begins at a node behaves, or null if there is no such node.</summary>
    ConversationSettings? Find(string node);

    /// <summary>Goes through the log again and on to the next pause after it. It reads and changes the world only after the end of the log,
    /// and puts all that it reads into it.</summary>
    /// <exception cref="ScriptChangedException">The text is no longer the one that the log was written with.</exception>
    ScriptStep Run(ScriptPlace place, IScriptWorld world);
}
