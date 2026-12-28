// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content;

/// <summary>Content that cannot be used. A mistake in the program is a standard exception instead.</summary>
public sealed class ContentException : Exception
{
    /// <summary>Makes the exception for a problem, with the exception that caused it, if there is one.</summary>
    public ContentException(ContentProblem problem, Exception? innerException = null)
        : base(problem?.ToString(), innerException)
    {
        ArgumentNullException.ThrowIfNull(problem);
        Problem = problem;
    }

    /// <summary>What is wrong with the content, and where.</summary>
    public ContentProblem Problem { get; }
}
