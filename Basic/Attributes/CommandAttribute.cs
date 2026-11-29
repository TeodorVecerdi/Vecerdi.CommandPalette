using System;
using JetBrains.Annotations;
using Vecerdi.CommandPalette.Core;

namespace Vecerdi.CommandPalette.Basic.Attributes;

[AttributeUsage(AttributeTargets.Method), MeansImplicitUse]
public sealed class CommandAttribute : Attribute {
    public string? DisplayName { get; set; }
    public string? ShortName { get; set; }
    public string? Description { get; set; }
    public string? ValidationMethod { get; set; }
    public string? IconPath { get; set; }
    public bool ShowOnlyWhenSearching { get; set; }
    public float Priority { get; set; } = 1.0f;
    public IconResource Icon => IconResource.Parse(IconPath);
}
