# Command Palette

A keyboard-first launcher for the Unity Editor. Press `Alt+]`, type a few letters, press Enter.

![The palette with nothing typed: recently used items first, then the commands](Documentation~/images/home.png)

It runs commands, finds menu entries, settings pages and assets, and answers small questions (a colour, a unit
conversion, a sum) without leaving the editor.

## What it finds

**Commands, menu entries, settings pages and assets**, all through one matcher. Letters match at the start of words
or in a run, so initials work (`rs` for Reload Scene, `navman` for NavigationManager) and a short query doesn't light
up everything that merely contains its letters.

![Searching "prof": settings pages and menu entries, with the matched letters underlined](Documentation~/images/search.png)

- **Commands** have short names. Typing one exactly (`os`, `rs`, `rc`) always selects that command.
- **Menu entries**: everything in the editor's main menu, from Unity, from packages and from your project.
- **Settings pages**: every page of Project Settings and Preferences, opened directly.
- **Assets**: every file under `Assets/` by name, and optionally the assets of packages.

What you used recently is listed first when the field is empty, and ranks a little higher while you type.

### Commands that take a value

A command can ask for a value from a list. Open Scene lists the project's scenes, most recently opened first:

![The Open Scene list](Documentation~/images/scenes.png)

Type a command's short name, a space, and some text to search inside it in one go: `os ma` lists the scenes matching
"ma".

### More than one thing to do

`Ctrl+K` lists everything the selected result can do. An asset can be opened, shown in the Project window, or have
its path or GUID copied; a menu entry can be run or have its path copied. `Ctrl+Enter` runs the second action
without opening the list.

![The actions list for a menu entry](Documentation~/images/actions.png)

## What it answers

Type a value and the answer appears on a card above the results. Enter copies it; the rows underneath copy it in
other forms.

![1920/16 px to rem](Documentation~/images/convert.png)

| Type | Get |
|---|---|
| `2*(3+4.5)` | 15 |
| `16px`, `1.5rem`, `1920/16 px to rem` | rem, px, Tailwind spacing steps |
| `90 frames in ms`, `16.667ms`, `60fps` | milliseconds, frames, frames per second |
| `10s * 60fps`, `4 * 01:30`, `01:30 at 24 fps` | 600 frames, 360 s, 2160 frames |
| `1rem + 4px`, `1rem + 4px in px` | 1.25rem, 20px |
| `100 MB / 10 s`, `10000.5kb / 20s in MB/s` | 10 MB/s, 0.500025 MB/s |
| `123.45 kB/s in MB/s`, `8 Mbps in MB/s` | 0.12345 MB/s, 1 MB/s |
| `4 GB / 8 Mbps in min`, `1.5 h * 6 Mbps in GB` | 66.67 min, 4.05 GB |
| `250 us`, `0.2ms in ns` | 0.25 ms, 200000 ns |
| `2^10`, `2*pi` | 1024, 6.283185 |
| `20% of 150`, `150 + 20%` | 30, 180 |
| `90deg`, `0.5 turn` | radians, degrees |
| `512 MB in GiB` | sizes in decimal and binary multiples |
| `0xFF`, `255 to hex`, `5 to bin` | the number in the other bases |
| `80%` | 0.8, and 204 on the 0 to 255 scale |
| `-6db`, `0.5 to db` | linear volume, decibels |
| `01:30`, `00:00:01:30` | seconds, frames |
| `text-lg`, `p-4`, `max-w-2xl` | Tailwind's named sizes in pixels and rem |
| `1920x1080` | the aspect ratio, 16:9 |
| `2048x2048 rgba32` | texture memory, with and without mipmaps |

Every number in an expression can carry its own unit. Adding and subtracting need both sides to measure the same
thing, and answer in the left side's unit; multiplying and dividing combine units, and a combination with no name of
its own is shown as it comes out. A rate can be written with its units (`kB/s`, `px per s`). End with `in <unit>` to choose the unit, or `at <n> fps` to convert between frames
and time at a rate other than the one in the settings.

Colours are read as hex (3, 4, 6 or 8 digits), `rgb()`, `rgba()`, `hsv()` or `hsl()`, and copied as any of those, or
as a `Color` or `Color32` constructor. Add `to hsv` (or another form) to ask for one directly.

![The colour #4c8fd6, with the forms it can be copied in](Documentation~/images/colour.png)

## Keys

| Key | Does |
|---|---|
| `Alt+]` | Open the palette (rebind under Edit > Shortcuts, "Tools/Command Palette") |
| `↑` `↓` | Move the selection |
| `Enter` | Run the selected result's first action |
| `Ctrl+Enter` | Run its second action (`Cmd` on macOS) |
| `Ctrl+K` | Show all its actions (`Cmd` on macOS) |
| `Esc` | Close the actions list, then clear the text, then leave the list of values, then close |
| `Backspace` on an empty field | Leave the list of values |

The palette closes when another window takes the focus. Turn that off in the settings to keep it open while you
look something up elsewhere.

## Adding your own commands

Mark a static method. Its name becomes the title and the title's initials its short name:

```csharp
using Vecerdi.CommandPalette;

internal static class MyCommands {
    [Command(Description = "Deletes the Library/Bee folder.", Icon = "d_TreeEditor.Trash")]
    private static void ClearBuildCache() { /* ... */ }

    // Shown only while this returns true.
    [Command(AvailableWhen = nameof(IsPlaying))]
    private static void RestartLevel() { /* ... */ }

    private static bool IsPlaying() => UnityEditor.EditorApplication.isPlaying;
}
```

A command can take one value, picked from a list that another static method on the same type provides:

```csharp
[Command(ShortName = "LL")]
private static void LoadLevel([Choices(nameof(Levels), Placeholder = "Level…")] string path) { /* ... */ }

private static IEnumerable<PaletteChoice<string>> Levels() =>
    Directory.GetFiles("Assets/Levels", "*.asset").Select(path => new PaletteChoice<string>(path, Path.GetFileNameWithoutExtension(path)) { Subtitle = path });
```

`Title`, `ShortName`, `Description`, `Icon` (the name of an editor icon) and `Priority` (the order when nothing is
typed) are all optional.

## Adding your own results

For anything that isn't a fixed command, register a provider from an `[InitializeOnLoadMethod]`.

A **list provider** hands over items and the palette matches and ranks them alongside everything else:

```csharp
internal sealed class BookmarksProvider : IPaletteListProvider {
    public string Section => "Bookmarks";
    public int Weight => 150;            // breaks ties between sections; commands are 300, assets 0
    public bool ShowWhenEmpty => false;  // list them before anything is typed?

    public IReadOnlyList<PaletteItem> GetItems() => Bookmarks.All.Select(bookmark =>
        new PaletteItem("bookmark:" + bookmark.Id, bookmark.Name) {
            Subtitle = bookmark.Path,
            Actions = [
                new PaletteAction("Go to", () => bookmark.Open()),
                PaletteAction.Copy("Copy path", bookmark.Path),
            ],
        }).ToList();
}

[InitializeOnLoadMethod]
private static void Register() => Palette.Register(new BookmarksProvider());
```

A **value provider** reads the query itself and answers it on a card:

```csharp
internal sealed class EpochProvider : IPaletteValueProvider {
    public PaletteValue? TryEvaluate(string query) =>
        long.TryParse(query, out var seconds) && seconds > 1_000_000_000
            ? new PaletteValue("Time", query, "Unix time", DateTimeOffset.FromUnixTimeSeconds(seconds).ToString("u"), "UTC")
            : null;
}
```

Nothing in a provider touches the window: items, actions and values are plain data.

## Settings

Preferences > Command Palette: the row density, whether the palette closes when it loses focus, which of menu entries, settings pages and assets are searched, and
the two numbers the conversions depend on (pixels per rem, frames per second). They are stored in the editor's
preferences, per user; the package keeps no asset in the project. The list of recently used items is per project, in
`UserSettings/`.

## Installing

Add the package by git URL in the Package Manager:

```
https://github.com/TeodorVecerdi/Vecerdi.CommandPalette.git
```

## Requirements and limits

- Written against Unity 6.7 and Unity 7 with a current C# compiler (C# 12 or later). It does not compile with the C# 9
  compiler that Unity 6 ships.
- On Windows 11 the window has rounded corners and a shadow, which the system draws. Elsewhere it is a plain
  rectangle with a border.
- Listing the editor's built-in menu entries and the settings pages uses two internal editor methods. If a future
  editor removes them, menu entries declared with `[MenuItem]` are still found, and settings pages are not.
