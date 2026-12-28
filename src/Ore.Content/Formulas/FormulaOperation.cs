// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Formulas;

/// <summary>What a step of a formula does with the values on the stack.</summary>
internal enum FormulaOperation : byte
{
    Number,
    Variable,

    /// <summary>Puts the base value of a variable on the stack.</summary>
    Base,

    Negate,
    Floor,
    Ceiling,
    Add,
    Subtract,
    Multiply,
    Divide,
    Power,
    Minimum,
    Maximum,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
    Equal,
    NotEqual,
    And,
    Or,
    Not,

    /// <summary>Puts the value of a function on the stack.</summary>
    Call,

    /// <summary>Goes on at another step, whose index is the <see cref="FormulaStep.Variable"/>.</summary>
    Jump,

    /// <summary>Takes a condition, and jumps if it is zero.</summary>
    JumpUnless,

    /// <summary>Jumps over the right side of an <see cref="And"/> and the operation, and leaves 0, if the left side is zero.</summary>
    JumpIfNone,

    /// <summary>Jumps over the right side of an <see cref="Or"/> and the operation, and leaves 1, if the left side is not zero.</summary>
    JumpIfAny,
}
