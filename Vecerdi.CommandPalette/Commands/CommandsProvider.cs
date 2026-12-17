using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Vecerdi.CommandPalette;

/// <summary>
/// The static methods marked with <see cref="CommandAttribute"/>, found once per code load. A command's helper
/// methods (<see cref="CommandAttribute.AvailableWhen"/>, <see cref="ChoicesAttribute"/>) are looked up on the
/// command's own type, so two types can use the same method name; a command whose declaration doesn't hold up is
/// reported once, by name, and left out.
/// </summary>
internal sealed class CommandsProvider : IPaletteListProvider {
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private sealed record Command(PaletteItem Item, Func<bool>? IsAvailable, float Priority);

    private List<Command>? m_Commands;

    public string Section => "Commands";
    public int Weight => 300;
    public bool ShowWhenEmpty => true;

    public IReadOnlyList<PaletteItem> GetItems() {
        m_Commands ??= Discover();
        return m_Commands.Where(command => command.IsAvailable?.Invoke() != false).Select(command => command.Item).ToList();
    }

    private static List<Command> Discover() {
        var commands = new List<Command>();
        foreach (var method in TypeCache.GetMethodsWithAttribute<CommandAttribute>()) {
            try {
                commands.Add(Create(method, method.GetCustomAttribute<CommandAttribute>()!));
            } catch (InvalidOperationException ex) {
                Debug.LogError($"Command Palette: {method.DeclaringType?.FullName}.{method.Name} is not listed. {ex.Message}");
            }
        }

        // Stable, so commands of equal priority keep the order the editor reports them in.
        return commands.OrderByDescending(command => command.Priority).ToList();
    }

    private static Command Create(MethodInfo method, CommandAttribute attribute) {
        if (!method.IsStatic) throw new InvalidOperationException("A command must be a static method.");

        var title = string.IsNullOrWhiteSpace(attribute.Title) ? ObjectNames.NicifyVariableName(method.Name) : attribute.Title!;
        var id = $"command:{method.DeclaringType!.FullName}.{method.Name}";
        var icon = string.IsNullOrEmpty(attribute.Icon) ? default : PaletteIcon.Editor(attribute.Icon!);

        Func<bool>? isAvailable = null;
        if (!string.IsNullOrEmpty(attribute.AvailableWhen)) {
            var check = FindHelper(method, attribute.AvailableWhen!, nameof(CommandAttribute.AvailableWhen));
            if (check.ReturnType != typeof(bool)) throw new InvalidOperationException($"{check.Name} must return bool.");

            isAvailable = (Func<bool>)check.CreateDelegate(typeof(Func<bool>));
        }

        var parameters = method.GetParameters();
        var item = parameters.Length switch {
            0 => new PaletteItem(id, title) { Actions = [new PaletteAction("Run", (Action)method.CreateDelegate(typeof(Action)))] },
            1 when parameters[0].GetCustomAttribute<ChoicesAttribute>() is { } choices => new PaletteItem(id, title) { Page = CreatePage(method, id, title, parameters[0], choices) },
            1 => throw new InvalidOperationException($"Its parameter needs [{nameof(ChoicesAttribute)[..^"Attribute".Length]}], naming the method that lists its values."),
            _ => throw new InvalidOperationException("A command takes no parameter, or one whose value is picked from a list."),
        };

        return new Command(
            new PaletteItem(item.Id, item.Title) {
                Subtitle = attribute.Description,
                ShortName = string.IsNullOrWhiteSpace(attribute.ShortName) ? Initials(title) : attribute.ShortName,
                Icon = icon,
                Actions = item.Actions,
                Page = item.Page,
            },
            isAvailable,
            attribute.Priority);
    }

    private static PalettePage CreatePage(MethodInfo method, string commandId, string title, ParameterInfo parameter, ChoicesAttribute attribute) {
        var source = FindHelper(method, attribute.Method, nameof(ChoicesAttribute));
        var expected = typeof(IEnumerable<>).MakeGenericType(typeof(PaletteChoice<>).MakeGenericType(parameter.ParameterType));
        if (!expected.IsAssignableFrom(source.ReturnType)) {
            throw new InvalidOperationException($"{source.Name} must return IEnumerable<PaletteChoice<{parameter.ParameterType.Name}>>.");
        }

        return new PalettePage(title, () => {
            var items = new List<PaletteItem>();
            foreach (IPaletteChoice choice in (IEnumerable)source.Invoke(null, null)!) {
                var value = choice.Value;
                items.Add(new PaletteItem($"{commandId}:{choice.Key ?? value?.ToString() ?? choice.Title}", choice.Title) {
                    Subtitle = choice.Subtitle,
                    Icon = choice.Icon,
                    Actions = [new PaletteAction(title, () => method.Invoke(null, [value]))],
                });
            }

            return items;
        }) { Placeholder = attribute.Placeholder };
    }

    /// <summary>A parameterless static method on the command's own type.</summary>
    private static MethodInfo FindHelper(MethodInfo command, string name, string role) =>
        command.DeclaringType!.GetMethod(name, StaticMembers, null, Type.EmptyTypes, null)
        ?? throw new InvalidOperationException($"{role} names '{name}', but {command.DeclaringType.Name} has no static method of that name without parameters.");

    private static string Initials(string title) {
        var initials = new StringBuilder();
        foreach (var word in title.Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
            if (char.IsLetterOrDigit(word[0])) initials.Append(char.ToUpperInvariant(word[0]));
        }

        return initials.ToString();
    }
}
