using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Brigid.UiPrimitivesReport;

/// <summary>
///     Finds each construction of a <c>UIElement</c> in the source and the name that it gets: from its initializer, or
///     from the constructor of its class. A name that is a parameter is read at each call, so a control that a helper
///     makes belongs to the class that calls the helper. It reads syntax only, with no build of the client.
/// </summary>
internal sealed class ControlScan
{
    private const int MAX_DEPTH = 6;

    //the parts of each class; the key has the classes around it (BankShopPanel.ItemRow)
    private readonly Dictionary<string, List<TypeDeclarationSyntax>> Classes = new(StringComparer.Ordinal);
    private readonly ILookup<string, InvocationExpressionSyntax> Calls;
    private readonly Dictionary<string, string> Constants = new(StringComparer.Ordinal);
    private readonly List<ChildControl> Found = [];

    private ControlScan(IEnumerable<(string Path, string Text)> sources)
    {
        var roots = sources.Select(source => CSharpSyntaxTree.ParseText(source.Text, path: source.Path).GetRoot()).ToList();

        foreach (var type in roots.SelectMany(root => root.DescendantNodes()).OfType<TypeDeclarationSyntax>())
        {
            if (!Classes.TryGetValue(KeyOf(type), out var parts))
                Classes[KeyOf(type)] = parts = [];

            parts.Add(type);
        }

        foreach (var field in roots.SelectMany(root => root.DescendantNodes()).OfType<FieldDeclarationSyntax>())
            if (field.Modifiers.Any(SyntaxKind.ConstKeyword))
                foreach (var one in field.Declaration.Variables)
                    if (one.Initializer?.Value is LiteralExpressionSyntax { Token.Value: string text })
                        Constants.TryAdd(one.Identifier.Text, text);

        Calls = roots.SelectMany(root => root.DescendantNodes())
                     .OfType<InvocationExpressionSyntax>()
                     .ToLookup(call => call.Expression switch
                     {
                         MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
                         SimpleNameSyntax name => name.Identifier.Text,
                         _ => string.Empty
                     });

        foreach (var creation in roots.SelectMany(root => root.DescendantNodes()).OfType<BaseObjectCreationExpressionSyntax>())
            if ((TypeOf(creation) is { } type) && (ClassOf(type, creation) is { } made) && IsControl(made))
                Add(creation, made);
    }

    /// <summary>Reads the source of the client in the repo at <paramref name="root" />.</summary>
    public static IReadOnlyList<ChildControl> OfClient(string root)
        => Run(
            Directory.EnumerateFiles(Path.Combine(root, "Brigid"), "*.cs", SearchOption.AllDirectories)
                     .Select(file => (Path.GetRelativePath(root, file).Replace('\\', '/'), File.ReadAllText(file)))
                     .Where(source => !source.Item1.StartsWith("Brigid/obj/", StringComparison.Ordinal)));

    public static IReadOnlyList<ChildControl> Run(IEnumerable<(string Path, string Text)> sources) => new ControlScan(sources).Found;

    private void Add(BaseObjectCreationExpressionSyntax creation, string made)
    {
        var names = NamesOf(creation, made);

        if (names.Count == 0)
            names = [(null, creation)];

        foreach (var (name, at) in names.Distinct())
            Found.Add(
                new ChildControl(
                    OwnerOf(at),
                    made,
                    name,
                    (name is null) && IsDecorative(creation),
                    at.SyntaxTree.FilePath,
                    at.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
    }

    private List<(string? Name, SyntaxNode At)> NamesOf(BaseObjectCreationExpressionSyntax creation, string made)
    {
        var name = creation.Initializer?.Expressions.OfType<AssignmentExpressionSyntax>().FirstOrDefault(IsName)?.Right;

        return name is not null
            ? Read(name, creation, 0)
            : FromConstructor(made, creation.ArgumentList?.Arguments ?? default, creation, 0);
    }

    //the name that the class gives itself, in its constructor or in the constructor of a base class
    private List<(string? Name, SyntaxNode At)> FromConstructor(string made, SeparatedSyntaxList<ArgumentSyntax> arguments, SyntaxNode at, int depth)
    {
        if ((depth > MAX_DEPTH) || !Classes.TryGetValue(made, out var parts))
            return [];

        var constructors = parts.SelectMany(part => part.Members).OfType<ConstructorDeclarationSyntax>().ToList();

        foreach (var constructor in constructors.Where(one => Takes(one.ParameterList, arguments)).DefaultIfEmpty(constructors.FirstOrDefault()))
        {
            var name = constructor?.DescendantNodes()
                                  .OfType<AssignmentExpressionSyntax>()
                                  .FirstOrDefault(assignment => IsName(assignment) && assignment.Parent is not InitializerExpressionSyntax)
                                  ?.Right;

            if (name is not null)
                return ParameterIndex(constructor!.ParameterList, name) is { } index
                    ? ArgumentAt(constructor.ParameterList, arguments, index) is { } argument ? Read(argument, at, depth + 1) : [("*", at)]
                    : Read(name, constructor, depth + 1) is { } own ? own.Select(one => (one.Name, at)).ToList() : [];

            if (constructor?.Initializer is { } next)
            {
                var target = next.ThisOrBaseKeyword.IsKind(SyntaxKind.ThisKeyword) ? made : BaseOf(made);

                return target is null ? [] : FromBase(target, next.ArgumentList.Arguments, constructor.ParameterList, arguments, at, depth);
            }
        }

        if (BaseOf(made) is not { } parent)
            return [];

        var primary = parts.FirstOrDefault(part => part.BaseList?.Types.FirstOrDefault() is PrimaryConstructorBaseTypeSyntax);

        return primary?.BaseList?.Types[0] is PrimaryConstructorBaseTypeSyntax { ArgumentList: { } given }
            ? FromBase(parent, given.Arguments, primary.ParameterList, arguments, at, depth)
            : FromConstructor(parent, default, at, depth + 1);
    }

    //a parameter that goes on to the base constructor is the argument of the construction
    private List<(string? Name, SyntaxNode At)> FromBase(
        string parent,
        SeparatedSyntaxList<ArgumentSyntax> given,
        ParameterListSyntax? parameters,
        SeparatedSyntaxList<ArgumentSyntax> arguments,
        SyntaxNode at,
        int depth)
    {
        var passed = given.Select(
            argument => (parameters is not null)
                        && (ParameterIndex(parameters, argument.Expression) is { } index)
                        && (ArgumentAt(parameters, arguments, index) is { } outer)
                ? argument.WithExpression(outer)
                : argument);

        return FromConstructor(parent, SyntaxFactory.SeparatedList(passed), at, depth + 1);
    }

    private List<(string? Name, SyntaxNode At)> Read(ExpressionSyntax expression, SyntaxNode at, int depth)
    {
        switch (expression)
        {
            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                return [(literal.Token.ValueText.Length == 0 ? null : literal.Token.ValueText, at)];

            case InterpolatedStringExpressionSyntax text:
                return
                [
                    (string.Concat(text.Contents.Select(part => part is InterpolatedStringTextSyntax plain ? plain.TextToken.ValueText : "*")), at)
                ];

            case ConditionalExpressionSyntax choice:
                return [.. Read(choice.WhenTrue, at, depth), .. Read(choice.WhenFalse, at, depth)];

            case IdentifierNameSyntax or MemberAccessExpressionSyntax when Constants.TryGetValue(expression.ToString().Split('.')[^1], out var constant):
                return [(constant, at)];

            case IdentifierNameSyntax when depth <= MAX_DEPTH:
                foreach (var around in at.AncestorsAndSelf())
                    if (around switch
                        {
                            MethodDeclarationSyntax method => (method.Identifier.Text, method.ParameterList),
                            LocalFunctionStatementSyntax local => (local.Identifier.Text, local.ParameterList),
                            _ => default((string Text, ParameterListSyntax ParameterList)?)
                        } is { } helper
                        && (ParameterIndex(helper.ParameterList, expression) is { } index))
                    {
                        var names = Calls[helper.Text]
                                    .Where(call => Takes(helper.ParameterList, call.ArgumentList.Arguments) && Reaches(call, around))
                                    .Select(call => (call, argument: ArgumentAt(helper.ParameterList, call.ArgumentList.Arguments, index)))
                                    .Where(use => use.argument is not null)
                                    .SelectMany(use => Read(use.argument!, use.call, depth + 1))
                                    .ToList();

                        return names.Count > 0 ? names : [("*", at)];
                    }

                break;
        }

        return [("*", at)];
    }

    //a call with no object before it is a call in the class of the helper, or in a class below it or in it
    private bool Reaches(InvocationExpressionSyntax call, SyntaxNode helper)
    {
        if (call.Expression is MemberAccessExpressionSyntax)
            return true;

        var target = OwnerOf(helper);
        var owner = OwnerOf(call);

        if (owner.StartsWith(target + ".", StringComparison.Ordinal))
            return true;

        for (var type = owner; type is not null; type = BaseOf(type))
            if (type == target)
                return true;

        return false;
    }

    private bool IsControl(string type)
    {
        for (var (current, depth) = ((string?)type, 0); (current is not null) && (depth < 30); current = BaseOf(current), depth++)
            if (current == "UIElement")
                return true;

        return false;
    }

    private string? BaseOf(string type)
        => Classes.TryGetValue(type, out var parts)
           && (parts.Select(part => (part, name: part.BaseList?.Types.FirstOrDefault()?.Type)).FirstOrDefault(one => one.name is not null) is
               { name: { } name, part: var at })
            ? ClassOf(SimpleName(name), at.Parent ?? at)
            : null;

    //a nested class hides a class with the same name outside
    private string? ClassOf(string name, SyntaxNode at)
    {
        for (var scope = at.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault(); scope is not null; scope = scope.Parent as TypeDeclarationSyntax)
            if (Classes.ContainsKey($"{KeyOf(scope)}.{name}"))
                return $"{KeyOf(scope)}.{name}";

        return Classes.ContainsKey(name) ? name : null;
    }

    private static string? TypeOf(BaseObjectCreationExpressionSyntax creation)
        => creation is ObjectCreationExpressionSyntax written
            ? written.Type is GenericNameSyntax generic ? generic.Identifier.Text : SimpleName(written.Type)
            : TargetType(creation) is { } type ? SimpleName(type) : null;

    //the type of a new() is the type of the variable, the property, the member or the method that it goes to
    private static TypeSyntax? TargetType(SyntaxNode creation)
        => creation.Parent switch
        {
            EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax variable } } => variable.Type,
            EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Type,
            ExpressionElementSyntax { Parent: CollectionExpressionSyntax list } => TargetType(list),
            InitializerExpressionSyntax { Parent: ArrayCreationExpressionSyntax array } => array.Type,
            ArrowExpressionClauseSyntax { Parent: MethodDeclarationSyntax method } => method.ReturnType,
            ArrowExpressionClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Type,
            ReturnStatementSyntax back => back.FirstAncestorOrSelf<MethodDeclarationSyntax>()?.ReturnType,
            ConditionalExpressionSyntax choice => TargetType(choice),
            AssignmentExpressionSyntax { Left: var left } => MemberType(left, creation),
            _ => null
        };

    private static TypeSyntax? MemberType(ExpressionSyntax target, SyntaxNode at)
    {
        var name = target is ElementAccessExpressionSyntax item ? item.Expression.ToString() : target.ToString();

        return at.Ancestors()
                 .OfType<TypeDeclarationSyntax>()
                 .SelectMany(type => type.Members)
                 .Select(
                     member => member switch
                     {
                         FieldDeclarationSyntax field when field.Declaration.Variables.Any(one => one.Identifier.Text == name) => field.Declaration.Type,
                         PropertyDeclarationSyntax property when property.Identifier.Text == name => property.Type,
                         _ => null
                     })
                 .FirstOrDefault(type => type is not null);
    }

    //the type of an array or a list is the type of its elements
    private static string SimpleName(TypeSyntax type)
        => type switch
        {
            NullableTypeSyntax nullable => SimpleName(nullable.ElementType),
            ArrayTypeSyntax array => SimpleName(array.ElementType),
            QualifiedNameSyntax name => SimpleName(name.Right),
            GenericNameSyntax { Identifier.Text: "List" or "IReadOnlyList" } list => SimpleName(list.TypeArgumentList.Arguments[0]),
            SimpleNameSyntax name => name.Identifier.Text,
            _ => type.ToString()
        };

    private static string KeyOf(TypeDeclarationSyntax type)
        => type.Parent is TypeDeclarationSyntax outer ? $"{KeyOf(outer)}.{type.Identifier.Text}" : type.Identifier.Text;

    private static string OwnerOf(SyntaxNode node)
        => node.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault() is { } type ? KeyOf(type) : string.Empty;

    private static bool IsName(AssignmentExpressionSyntax assignment) => assignment.Left is IdentifierNameSyntax { Identifier.Text: "Name" };

    private static bool Takes(ParameterListSyntax parameters, SeparatedSyntaxList<ArgumentSyntax> arguments)
        => (arguments.Count <= parameters.Parameters.Count)
           && (arguments.Count >= parameters.Parameters.Count(parameter => parameter.Default is null))
           && arguments.All(argument => argument.NameColon is not { } named || parameters.Parameters.Any(one => one.Identifier.Text == named.Name.Identifier.Text));

    private static int? ParameterIndex(ParameterListSyntax parameters, ExpressionSyntax expression)
        => (expression is IdentifierNameSyntax name)
           && (parameters.Parameters.IndexOf(parameter => parameter.Identifier.Text == name.Identifier.Text) is >= 0 and var index)
            ? index
            : null;

    private static ExpressionSyntax? ArgumentAt(ParameterListSyntax parameters, SeparatedSyntaxList<ArgumentSyntax> arguments, int index)
        => arguments.FirstOrDefault(argument => argument.NameColon?.Name.Identifier.Text == parameters.Parameters[index].Identifier.Text)?.Expression
           ?? ((index < arguments.Count) && (arguments[index].NameColon is null) ? arguments[index].Expression : parameters.Parameters[index].Default?.Value);

    private static bool IsDecorative(SyntaxNode creation)
        => creation.AncestorsAndSelf()
                   .FirstOrDefault(node => node is StatementSyntax or MemberDeclarationSyntax)
                   ?.GetLeadingTrivia()
                   .Any(trivia => trivia.ToString().StartsWith("//decorative:", StringComparison.Ordinal))
           ?? false;
}
