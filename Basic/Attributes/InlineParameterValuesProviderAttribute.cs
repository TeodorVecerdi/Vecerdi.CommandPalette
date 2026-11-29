using System;
using JetBrains.Annotations;

namespace Vecerdi.CommandPalette.Basic.Attributes;

[AttributeUsage(AttributeTargets.Method), MeansImplicitUse]
public sealed class InlineParameterValuesProviderAttribute : Attribute { }
