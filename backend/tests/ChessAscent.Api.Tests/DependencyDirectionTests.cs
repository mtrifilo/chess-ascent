using System.Reflection;
using System.Text.RegularExpressions;
using ChessAscent.Api.Tests.Infrastructure.Engine;

namespace ChessAscent.Api.Tests;

// The API project is one assembly, so the compiler accepts a reference
// between its four folders in any direction. These tests stand in for the
// check four separate projects would get from the compiler:
//   - Domain/ depends on nothing else in the project;
//   - Application/ depends only on Domain/;
//   - Infrastructure/ depends on Application/ and Domain/, not on Web/;
//   - Web/ depends on Application/ and Domain/, not on Infrastructure/.
// Program.cs is the one place that sees all four: it is the start-up code
// that calls each folder's registration and mapping methods. The exception
// covers exactly the class the compiler makes of Program.cs's top-level
// statements, Program, and the classes nested in it (the state machine of
// its asynchronous Main, and its lambdas), and
// NoTypeInAFolderUsesATypeInAFolderItMustNotDependOn also fails when a type
// in a folder uses Program. The registration methods themselves (AddGames,
// AddAccounts and the rest) sit in the folders and are held to their
// folder's rule like any other code. No type of this project is excepted.
//
// Only types of this project count: a folder's use of a library is not
// checked here. So Web/ naming ASP.NET Core Identity's own types
// (UserManager, SignInManager, IdentityUser), as the accounts endpoints and
// every games endpoint do to find the signed-in player, needs no exception:
// Identity is the framework's layer over storage, and the project's code
// that stores accounts is in Infrastructure/Accounts.
//
// A folder is told by namespace, which this project keeps equal to the
// folder (ChessAscent.Api.Web.Games for Web/Games). What the compiled form
// does not show is listed on TypeReferences;
// NoSourceFileInAFolderNamesANamespaceItMustNotDependOn reads the source
// for it, EverySourceFileIsInOneOfTheFourFoldersOrIsProgramCs leaves no file
// unread, and NoGlobalUsingBringsAFolderNamespaceIntoEveryFile keeps the
// source from hiding a namespace behind a global using.
public sealed partial class DependencyDirectionTests
{
    // LEARN: Assembly.GetTypes() lists every type compiled into the
    // assembly, which Java's reflection cannot do for a jar or a module:
    // there a tool such as ArchUnit's ClassFileImporter reads the class files
    // to find them. The list includes the types the compiler makes for you,
    // nested in the type they come from (a lambda's <>c class, an async
    // method's <RunAsync>d__3 state machine), which is where the code of
    // those methods ends up; they are read like any other type. The reader
    // in TypeReferences is written here rather than taken from a library such
    // as ArchUnitNET, because the project adds no package for this test.
    private static readonly Assembly Api = typeof(Program).Assembly;

    // What each folder may refer to, besides itself, and the rule a
    // reference elsewhere breaks.
    private static readonly Dictionary<string, (string[] MayUse, string Rule)> Rules = new()
    {
        ["Domain"] = ([], "Domain/ depends on nothing else in the project"),
        ["Application"] = (["Domain"], "Application/ depends only on Domain/"),
        ["Infrastructure"] = (["Application", "Domain"], "Infrastructure/ depends only on Application/ and Domain/, never on Web/"),
        ["Web"] = (["Application", "Domain"], "Web/ depends only on Application/ and Domain/, never on Infrastructure/; only Program.cs puts the two together"),
    };

    private static readonly string[] Layers = [.. Rules.Keys];

    [Fact]
    public void NoTypeInAFolderUsesATypeInAFolderItMustNotDependOn()
    {
        var violations = Api.GetTypes()
            .Where(type => LayerOf(type) is not null)
            .SelectMany(type => Uses(type)
                .Select(reference => (Reference: reference, Rule: BrokenRule(type, reference.Target)))
                .Where(use => use.Rule is not null)
                .GroupBy(use => (use.Reference.Target, Rule: use.Rule!))
                .Select(uses => Violation(type, uses.Key.Target, uses.Key.Rule, [.. uses.Select(use => use.Reference.Where).Distinct()])))
            .Order(StringComparer.Ordinal)
            .ToList();

        FailIfAny(
            violations,
            "These types use a type in a folder their own folder must not depend on. Move the code to a folder its rule lets use what it needs, or turn the reference round: declare what it needs in the inner folder and implement it in the outer one.");
    }

    // Every type is in one of the four folders, so that none can sit
    // outside them and be used by all four as a way round the rules. The
    // exceptions are Program and the types the compiler and the source
    // generators write, whose names start with '<', which no hand-written
    // type's can. (A file-local type's can, but what a folder's type uses
    // through one is charged to that type: see Uses.)
    [Fact]
    public void EveryTypeIsInOneOfTheFourFoldersOrIsTheStartUpCodeOrIsGenerated()
    {
        var outside = Api.GetTypes()
            .Where(type => LayerOf(type) is null && !IsStartUpCode(type) && !IsGenerated(type))
            .Select(type => type.FullName ?? type.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

        FailIfAny(
            outside,
            "These types are in none of Domain/, Application/, Infrastructure/ and Web/. Move each to the folder its job belongs in, with that folder's namespace. A type a source generator wrote whose name does not start with '<' needs a case of its own in IsGenerated.");
    }

    // The source scan below reads each folder's files, so a file outside the
    // four folders could name any namespace unread, whatever it declares.
    [Fact]
    public void EverySourceFileIsInOneOfTheFourFoldersOrIsProgramCs()
    {
        var outside = SourceFiles()
            .Select(file => Path.GetRelativePath(Project, file))
            .Where(path => path != "Program.cs" && !Layers.Contains(path.Split(Path.DirectorySeparatorChar)[0]))
            .Order(StringComparer.Ordinal)
            .ToList();

        FailIfAny(
            outside,
            "These source files are in none of Domain/, Application/, Infrastructure/ and Web/. Move each to the folder its job belongs in.");
    }

    // What the compiled form cannot show (a constant, nameof, a doc comment's
    // link, a using directive kept only for one of those) still names the
    // namespace it comes from in the source. So each source file under a
    // folder is read for the name of a namespace its rule does not allow,
    // whether in a using directive, a qualified name or a comment, and for an
    // alias of the project's root namespace, through which any folder's
    // names could be written without naming the folder.
    [Fact]
    public void NoSourceFileInAFolderNamesANamespaceItMustNotDependOn()
    {
        var violations = new List<string>();
        foreach (var file in SourceFiles())
        {
            var path = Path.GetRelativePath(Project, file);
            var layer = path.Split(Path.DirectorySeparatorChar)[0];
            if (!Rules.TryGetValue(layer, out var rules))
            {
                continue;
            }

            var source = Joined(File.ReadAllText(file));
            foreach (Match match in NamespaceName().Matches(source.Text))
            {
                var named = match.Groups["layer"].Value;
                if (named != layer && !rules.MayUse.Contains(named))
                {
                    violations.Add($"{path}:{source.LineAt(match.Index)} names {match.Value}: {rules.Rule}.");
                }
            }

            foreach (Match match in RootAlias().Matches(source.Text))
            {
                violations.Add($"{path}:{source.LineAt(match.Index)} has {match.Value.Trim()}, an alias that hides which folder a name is in.");
            }
        }

        FailIfAny(
            violations,
            "These lines name a namespace their folder must not depend on, in code or in a comment. In a comment, name the folder as a path (Infrastructure/Games) rather than a type or a <see cref> that needs a using. In code, move the code, or turn the reference round.");
    }

    // A global using brings a namespace into every file without any of them
    // naming it, so a folder could use a constant, a nameof or a doc link
    // from a folder it must not depend on with nothing in its own source to
    // show it. None may name the project's namespaces. Three places are read:
    // the source files; every MSBuild file under backend/, for a <Using>
    // item; and the global usings the build generated from those items, with
    // MSBuild's properties already replaced by their values.
    [Fact]
    public void NoGlobalUsingBringsAFolderNamespaceIntoEveryFile()
    {
        var backend = Path.Combine(SetUpScripts.RepositoryRoot, "backend");
        var generated = Directory.EnumerateFiles(Path.Combine(Project, "obj"), "*.GlobalUsings.g.cs", SearchOption.AllDirectories).ToList();
        generated.Should().NotBeEmpty("the build writes the project's global usings under obj/");

        var violations = new List<string>();
        foreach (var file in SourceFiles().Concat(generated))
        {
            var source = Joined(File.ReadAllText(file));
            foreach (Match match in GlobalUsing().Matches(source.Text))
            {
                var target = match.Groups["target"].Value;
                if (target == "ChessAscent" || target == "ChessAscent.Api" || target.StartsWith("ChessAscent.Api.", StringComparison.Ordinal))
                {
                    violations.Add($"{Path.GetRelativePath(backend, file)}:{source.LineAt(match.Index)}: global using of {target}");
                }
            }
        }

        var buildFiles = Directory.EnumerateFiles(backend, "*.*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".csproj" or ".props" or ".targets")
            .Where(file => !file.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"));
        foreach (var file in buildFiles)
        {
            var text = File.ReadAllText(file);
            foreach (Match match in UsingItem().Matches(text))
            {
                var line = text.AsSpan(0, match.Index).Count('\n') + 1;
                violations.Add($"{Path.GetRelativePath(backend, file)}:{line}: {Regex.Replace(match.Value, @"\s+", " ")}");
            }
        }

        FailIfAny(
            violations,
            "These bring a namespace of the project into every file. Remove them, and write a using in each file that may use that folder.");
    }

    private static readonly string Project = Path.Combine(SetUpScripts.RepositoryRoot, "backend", "src", "ChessAscent.Api");

    // The API project's own source files, without the build's output.
    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(Project, "*.cs", SearchOption.AllDirectories)
            .Where(file => Path.GetRelativePath(Project, file).Split(Path.DirectorySeparatorChar)[0] is not ("bin" or "obj"));

    // The source with the white space around each dot taken out, since C#
    // allows "ChessAscent . Api" and a name split over lines, and with the
    // line of each character kept, for the messages.
    private static (string Text, Func<int, int> LineAt) Joined(string source)
    {
        var text = new System.Text.StringBuilder(source.Length);
        var lines = new List<int>(source.Length);
        var line = 1;
        for (var index = 0; index < source.Length; index++)
        {
            var character = source[index];
            if (char.IsWhiteSpace(character) && (EndsWithDot(text) || NextNonSpaceIsDot(source, index)))
            {
                line += character == '\n' ? 1 : 0;
                continue;
            }

            text.Append(character);
            lines.Add(line);
            line += character == '\n' ? 1 : 0;
        }

        return (text.ToString(), at => lines[at]);
    }

    private static bool EndsWithDot(System.Text.StringBuilder text) => text.Length > 0 && text[^1] == '.';

    private static bool NextNonSpaceIsDot(string source, int index)
    {
        while (index < source.Length && char.IsWhiteSpace(source[index]))
        {
            index++;
        }

        return index < source.Length && source[index] == '.';
    }

    // The types source uses, and, for each type outside the four folders it
    // uses apart from Program (one the compiler or a generator wrote, such as
    // a file-local class), the types that one uses in turn, and so on. So no
    // such type can carry a use from one folder to another: what source uses
    // through it is charged to source.
    private static IEnumerable<TypeReference> Uses(Type source)
    {
        var seen = new HashSet<Type> { source };
        var pending = new Queue<(Type Type, string Through)>();
        pending.Enqueue((source, ""));
        while (pending.TryDequeue(out var next))
        {
            foreach (var reference in TypeReferences.Of(next.Type))
            {
                yield return next.Through.Length == 0 ? reference : reference with { Where = $"{reference.Where}, {next.Through}" };

                var target = reference.Target;
                if (target.Assembly != Api || LayerOf(target) is not null || IsStartUpCode(target))
                {
                    continue;
                }

                var outermost = Outermost(target);
                foreach (var part in Api.GetTypes().Where(type => Outermost(type) == outermost))
                {
                    if (seen.Add(part))
                    {
                        pending.Enqueue((part, $"through {Name(part)}, which it uses"));
                    }
                }
            }
        }
    }

    // Fails with every finding on a line of its own, so all of them can be
    // fixed from one run.
    private static void FailIfAny(List<string> findings, string heading)
    {
        if (findings.Count > 0)
        {
            Assert.Fail(string.Join(Environment.NewLine, findings.Prepend(heading)));
        }
    }

    // The rule a use of target by source breaks; null when the rules allow it.
    private static string? BrokenRule(Type source, Type target)
    {
        if (target.Assembly != Api)
        {
            return null;
        }

        if (IsStartUpCode(target))
        {
            return "no folder depends on the start-up code in Program.cs";
        }

        var sourceLayer = LayerOf(source)!;
        var targetLayer = LayerOf(target);
        return targetLayer is null || targetLayer == sourceLayer || Rules[sourceLayer].MayUse.Contains(targetLayer)
            ? null
            : Rules[sourceLayer].Rule;
    }

    // One line for every use of target by source: the two types, their
    // folders, the first place the use is found, and the rule it breaks.
    private static string Violation(Type source, Type target, string rule, List<string> places)
    {
        var more = places.Count switch
        {
            1 => "",
            2 => " and 1 more place",
            _ => $" and {places.Count - 1} more places",
        };
        return $"{Name(source)} ({FolderOf(source)}) uses {Name(target)} ({FolderOf(target)}), "
            + $"in {places[0]}{more}: {rule}.";
    }

    private static string FolderOf(Type type) => LayerOf(type) is { } layer ? $"{layer}/" : "Program.cs";

    // The folder a type is in, by its namespace; null for a type in none of
    // the four. A nested type has the namespace of the type it is nested in.
    private static string? LayerOf(Type type) =>
        Layers.FirstOrDefault(layer =>
            type.Namespace == $"ChessAscent.Api.{layer}"
            || type.Namespace?.StartsWith($"ChessAscent.Api.{layer}.", StringComparison.Ordinal) == true);

    private static bool IsStartUpCode(Type type) => Outermost(type) == typeof(Program);

    // A type the compiler or a source generator wrote, such as an anonymous
    // type, the class behind a collection expression, or the OpenAPI
    // generator's cache of doc comments. Their names start with '<', which a
    // name in C# cannot, so the only hand-written type that passes for one is
    // a file-local (`file`) class, whose compiled name has the same shape;
    // what a folder's type uses through such a class is charged to it (see
    // Uses). An attribute such as [GeneratedCode] could be put on any type,
    // and is not taken as proof.
    private static bool IsGenerated(Type type) => Outermost(type).Name.StartsWith('<');

    private static Type Outermost(Type type)
    {
        while (type.DeclaringType is { } declaring)
        {
            type = declaring;
        }

        return type;
    }

    private static string Name(Type type) => (type.FullName ?? type.Name).Replace("ChessAscent.Api.", "", StringComparison.Ordinal);

    // A namespace of one of the four folders, in full, such as
    // ChessAscent.Api.Web.Games, or as code inside the project can also write
    // it, relative to ChessAscent or to ChessAscent.Api, such as
    // Api.Web.Games.HintResponse or Web.Games.HintResponse.
    [GeneratedRegex(@"(?<![\w.])(?:global::)?(?:(?:ChessAscent\.)?Api\.(?<layer>Domain|Application|Infrastructure|Web)\b|(?<layer>Domain|Application|Infrastructure|Web)\.(?=[A-Z]))[\w.]*")]
    private static partial Regex NamespaceName();

    // A global using of any kind (static, or an alias), with the namespace
    // or type it names.
    [GeneratedRegex(@"\bglobal\s+using\s+(?:static\s+)?(?:\w+\s*=\s*)?(?:global::)?(?<target>[\w.]+)")]
    private static partial Regex GlobalUsing();

    // A using alias of the project's root namespace, or of ChessAscent.
    [GeneratedRegex(@"\busing\s+\w+\s*=\s*(?:global::)?ChessAscent(?:\.Api)?\s*;")]
    private static partial Regex RootAlias();

    // An MSBuild <Using> item that names the project's namespaces, or builds
    // its name from a property, over as many lines as it takes.
    [GeneratedRegex(@"<Using\b[^>]*\b(?:Include|Update)\s*=\s*[""'][^""']*(?:ChessAscent|\$\()[^""']*[""'][^>]*>")]
    private static partial Regex UsingItem();
}
