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
// for it, and NoGlobalUsingBringsAFolderNamespaceIntoEveryFile keeps the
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
            .SelectMany(type => TypeReferences.Of(type)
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
    // type's can.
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

    // What the compiled form cannot show (a constant, nameof, a doc comment's
    // link, a using directive kept only for one of those) still names the
    // namespace it comes from in the source. So each source file under a
    // folder is read for the name of a namespace its rule does not allow,
    // whether in a using directive, a qualified name or a comment.
    [Fact]
    public void NoSourceFileInAFolderNamesANamespaceItMustNotDependOn()
    {
        var project = Path.Combine(SetUpScripts.RepositoryRoot, "backend", "src", "ChessAscent.Api");
        var violations = new List<string>();
        foreach (var layer in Layers)
        {
            var (mayUse, rule) = Rules[layer];
            foreach (var file in Directory.EnumerateFiles(Path.Combine(project, layer), "*.cs", SearchOption.AllDirectories))
            {
                var lines = File.ReadAllLines(file);
                for (var index = 0; index < lines.Length; index++)
                {
                    foreach (Match match in NamespaceName().Matches(lines[index]))
                    {
                        var named = match.Groups["layer"].Value;
                        if (named != layer && !mayUse.Contains(named))
                        {
                            violations.Add(
                                $"{Path.GetRelativePath(project, file)}:{index + 1} names {match.Value}: {rule}.");
                        }
                    }
                }
            }
        }

        FailIfAny(
            violations,
            "These lines name a namespace their folder must not depend on, in code or in a comment. In a comment, name the folder as a path (Infrastructure/Games) rather than a type or a <see cref> that needs a using. In code, move the code, or turn the reference round.");
    }

    // A global using, in any file of the project or in its build files,
    // brings a namespace into every file without any of them naming it, so
    // a folder could use a constant, a nameof or a doc link from a folder it
    // must not depend on with nothing in its own source to show it. None may
    // name one of the four folders' namespaces.
    [Fact]
    public void NoGlobalUsingBringsAFolderNamespaceIntoEveryFile()
    {
        var backend = Path.Combine(SetUpScripts.RepositoryRoot, "backend");
        var project = Path.Combine(backend, "src", "ChessAscent.Api");
        var sources = Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(project, file));
        var buildFiles = Directory.EnumerateFiles(project, "*.csproj")
            .Concat(Directory.EnumerateFiles(backend, "Directory.Build.*"))
            .Concat(Directory.EnumerateFiles(Path.Combine(backend, "src"), "Directory.Build.*"));
        var violations = new List<string>();
        foreach (var file in sources.Concat(buildFiles))
        {
            var lines = File.ReadAllLines(file);
            for (var index = 0; index < lines.Length; index++)
            {
                if (GlobalUsingOfAFolder().IsMatch(lines[index]))
                {
                    violations.Add($"{Path.GetRelativePath(backend, file)}:{index + 1}: {lines[index].Trim()}");
                }
            }
        }

        FailIfAny(
            violations,
            "These lines bring a folder's namespace into every file of the project. Remove them, and write a using in each file that may use that folder.");
    }

    private static bool IsBuildOutput(string project, string file)
    {
        var first = Path.GetRelativePath(project, file).Split(Path.DirectorySeparatorChar)[0];
        return first is "bin" or "obj";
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
    // name in C# cannot, so a hand-written type cannot pass for one; an
    // attribute such as [GeneratedCode] could be put on any type, and is not
    // taken as proof.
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

    // A global using, of any kind (static, or an alias), or an MSBuild
    // <Using> item, that names a namespace of one of the four folders.
    [GeneratedRegex(@"(^\s*global\s+using\b.*\bChessAscent\.Api\.(Domain|Application|Infrastructure|Web)\b)|(<Using\b[^>]*\bChessAscent\.Api\.(Domain|Application|Infrastructure|Web)\b)")]
    private static partial Regex GlobalUsingOfAFolder();
}
