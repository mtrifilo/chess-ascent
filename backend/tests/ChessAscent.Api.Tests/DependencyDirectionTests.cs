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
// its asynchronous Main, and its lambdas); a type in a folder that uses
// Program fails like any other wrong-way use. The registration methods
// themselves (AddGames, AddAccounts and the rest) sit in the folders and are
// held to their folder's rule like any other code. No type of this project
// is excepted.
//
// Only types of this project count: a folder's use of a library is not
// checked. So Web/ naming ASP.NET Core Identity's own types (UserManager,
// SignInManager, IdentityUser), as the accounts endpoints and every games
// endpoint do to find the signed-in player, needs no exception: Identity is
// the framework's layer over storage, and the project's code that stores
// accounts is in Infrastructure/Accounts.
//
// A folder is told by namespace, which the build keeps equal to the folder
// (ChessAscent.Api.Web.Games for Web/Games): .editorconfig turns on IDE0130
// for the API project, and a namespace out of step with its folder fails the
// build. A file that declares no namespace is not IDE0130's to catch; its
// types are outside the four folders, which the second test refuses.
//
// The tests guard against mistakes, such as a using left behind or a type
// reached for across the rule, not against a reference hidden on purpose.
// What they see:
//   - what each type uses once compiled: its base type, interfaces,
//     attributes, fields, properties, signatures, and the types, methods and
//     fields its method bodies name (see TypeReferences);
//   - a folder's full namespace (ChessAscent.Api.Infrastructure...) written
//     anywhere in a file of another folder, in a using, a qualified name, a
//     doc comment's link or a plain comment.
// What they do not see:
//   - a constant, an enum value, a nameof, a doc comment's link, or an
//     attribute on an event or on a generic type's or method's type
//     parameter, that refers to a forbidden folder's type without that
//     folder's full namespace written in the file (with a using it is seen):
//     the compiler leaves no trace of the type that reflection reads, and a
//     name written relative to ChessAscent.Api, such as
//     Infrastructure.Games.GameStore, does not match the scan;
//   - a nameof or a doc comment's link to Program, which is in no namespace
//     the scan could look for;
//   - a reference hidden on purpose, for instance through an alias, a global
//     using, a build file, or a file-local class in the global namespace.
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

    private static readonly string Project = Path.Combine(SetUpScripts.RepositoryRoot, "backend", "src", "ChessAscent.Api");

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
    // generators write, whose names start with '<'.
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
            "These types are in none of Domain/, Application/, Infrastructure/ and Web/. Move each to the folder its job belongs in, with that folder's namespace.");
    }

    // The source scan below reads each folder's files, so a file outside the
    // four folders would go unread.
    [Fact]
    public void EverySourceFileIsInOneOfTheFourFoldersOrIsProgramCs()
    {
        var outside = SourceFiles()
            .Select(file => Path.GetRelativePath(Project, file))
            .Where(path => path != "Program.cs" && !Layers.Contains(FolderOfFile(path)))
            .Order(StringComparer.Ordinal)
            .ToList();

        FailIfAny(
            outside,
            "These source files are in none of Domain/, Application/, Infrastructure/ and Web/. Move each to the folder its job belongs in.");
    }

    // What the compiled form cannot show (a constant, a nameof, a doc
    // comment's link, a using kept only for one of those) still names the
    // namespace it comes from when it is written in full. So each line of
    // each folder's files, comments included, is read for the full namespace
    // of a folder its rule does not allow: a comment in Application/ should
    // not point into Infrastructure/ either.
    [Fact]
    public void NoSourceFileInAFolderNamesANamespaceItMustNotDependOn()
    {
        var violations = new List<string>();
        foreach (var file in SourceFiles())
        {
            var path = Path.GetRelativePath(Project, file);
            if (!Rules.TryGetValue(FolderOfFile(path), out var rules))
            {
                continue;
            }

            var lines = File.ReadAllLines(file);
            for (var index = 0; index < lines.Length; index++)
            {
                foreach (Match match in FolderNamespace().Matches(lines[index]))
                {
                    var named = match.Groups["layer"].Value;
                    if (named != FolderOfFile(path) && !rules.MayUse.Contains(named))
                    {
                        violations.Add($"{path}:{index + 1} names {match.Value}: {rules.Rule}.");
                    }
                }
            }
        }

        FailIfAny(
            violations,
            "These lines name a namespace their folder must not depend on, in code or in a comment. In a comment, name the folder as a path (Infrastructure/Games) rather than a type or a <see cref> that needs a using. In code, move the code, or turn the reference round.");
    }

    // The API project's own source files, without the build's output.
    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(Project, "*.cs", SearchOption.AllDirectories)
            .Where(file => FolderOfFile(Path.GetRelativePath(Project, file)) is not ("bin" or "obj"));

    private static string FolderOfFile(string path) => path.Split(Path.DirectorySeparatorChar)[0];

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
    // generator's cache of doc comments: their names start with '<', which a
    // name in C# cannot. A file-local class's compiled name has the same
    // shape: one in a folder's namespace is read like any other type there,
    // and only one outside the four folders is let through.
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

    // The full namespace of one of the four folders, such as
    // ChessAscent.Api.Web.Games.
    [GeneratedRegex(@"\bChessAscent\.Api\.(?<layer>Domain|Application|Infrastructure|Web)\b(?:\.\w+)*")]
    private static partial Regex FolderNamespace();
}
