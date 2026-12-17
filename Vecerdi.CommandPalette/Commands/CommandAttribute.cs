using System;
using JetBrains.Annotations;

namespace Vecerdi.CommandPalette;

/// <summary>
/// Lists a static method in the palette as a command. The method takes nothing, or one parameter marked with
/// <see cref="ChoicesAttribute"/>, whose value is then picked from a list.
/// </summary>
[AttributeUsage(AttributeTargets.Method), MeansImplicitUse]
public sealed class CommandAttribute : Attribute {
    /// <summary>The name shown. Defaults to the method's name, spaced out.</summary>
    public string? Title { get; set; }

    /// <summary>A few letters that select the command outright. Defaults to the title's initials.</summary>
    public string? ShortName { get; set; }

    public string? Description { get; set; }

    /// <summary>The name of an editor icon, such as <c>d_unitylogo</c>.</summary>
    public string? Icon { get; set; }

    /// <summary>
    /// A static method on the same type, taking nothing and returning bool, that says whether the command is available
    /// right now. Name it with <c>nameof</c>.
    /// </summary>
    public string? AvailableWhen { get; set; }

    /// <summary>Orders the commands when nothing is typed, highest first.</summary>
    public float Priority { get; set; } = 1.0f;
}

/// <summary>
/// Marks a command's parameter as picked from a list. <paramref name="method"/> names a static method on the same
/// type that takes nothing and returns the choices, as an <c>IEnumerable</c> of <see cref="PaletteChoice{T}"/> of the
/// parameter's type. Name it with <c>nameof</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class ChoicesAttribute(string method) : Attribute {
    public string Method { get; } = method;

    /// <summary>Shown in the empty search field while the list is open.</summary>
    public string? Placeholder { get; set; }
}

/// <summary>One value a command's parameter can take, and how the list shows it.</summary>
public sealed class PaletteChoice<T>(T value, string title) : IPaletteChoice {
    public T Value { get; } = value;
    public string Title { get; } = title;
    public string? Subtitle { get; init; }
    public PaletteIcon Icon { get; init; }

    /// <summary>
    /// Identifies the choice across sessions, for recency. Defaults to the value's text, which suits a path or a name;
    /// set it when the value's text isn't stable.
    /// </summary>
    public string? Key { get; init; }

    object? IPaletteChoice.Value => Value;
}

internal interface IPaletteChoice {
    object? Value { get; }
    string Title { get; }
    string? Subtitle { get; }
    PaletteIcon Icon { get; }
    string? Key { get; }
}
