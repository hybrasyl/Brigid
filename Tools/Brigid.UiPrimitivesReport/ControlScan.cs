using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using NameAt = (string? Name, Microsoft.CodeAnalysis.SyntaxNode At);

namespace Brigid.UiPrimitivesReport;

/// <summary>
///     Finds each construction of a <c>UIElement</c> in the source and the name that it gets: from its initializer, or
///     from the constructor of its class. A name that is a parameter is read at each call, so a control that a helper
///     makes belongs to the class that calls the helper; a constructor is a helper too. It reads syntax only, with no build
///     of the client.
/// </summary>
internal sealed class ControlScan
{
    private const int MAX_DEPTH = 6;

    //the parts of each class; the key has the classes around it (BankShopPanel.ItemRow)
    private readonly ILookup<string, TypeDeclarationSyntax> Classes;

    //the calls of each method by its name, and of each constructor by its class, with those of the subclasses
    private readonly ILookup<string, (ArgumentListSyntax Arguments, SyntaxNode At)> Calls;
    private readonly ILookup<string, (ArgumentListSyntax Arguments, SyntaxNode At)> Constructions;
    private readonly Dictionary<string, string> Constants = new(StringComparer.Ordinal);
    private readonly List<ChildControl> Found = [];

    private ControlScan(IEnumerable<(string Path, string Text)> sources)
    {
        var nodes = sources.SelectMany(source => CSharpSyntaxTree.ParseText(source.Text, path: source.Path).GetRoot().DescendantNodes()).ToList();

        Classes = nodes.OfType<TypeDeclarationSyntax>().ToLookup(KeyOf, StringComparer.Ordinal);

        foreach (var field in nodes.OfType<FieldDeclarationSyntax>().Where(field => field.Modifiers.Any(SyntaxKind.ConstKeyword)))
            foreach (var one in field.Declaration.Variables)
                if (one.Initializer?.Value is LiteralExpressionSyntax { Token.Value: string text })
                    Constants.TryAdd($"{OwnerOf(field)}.{one.Identifier.Text}", text);

        Calls = nodes.OfType<InvocationExpressionSyntax>()
                     .ToLookup(
                         call => call.Expression switch
                         {
                             MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
                             SimpleNameSyntax name => name.Identifier.Text,
                             _ => string.Empty
                         },
                         call => (call.ArgumentList, (SyntaxNode)call));

        var creations = nodes.OfType<BaseObjectCreationExpressionSyntax>()
                             .Select(creation => (creation, made: TypeOf(creation) is { } type ? ClassOf(type, creation) : null))
                             .Where(one => one.made is not null)
                             .ToList();

        Constructions = creations.Select(one => (Class: one.made, Arguments: one.creation.ArgumentList, At: (SyntaxNode)one.creation))
                                .Concat(
                                    nodes.OfType<ConstructorInitializerSyntax>()
                                         .Select(next => (Class: TargetOf(next), Arguments: (ArgumentListSyntax?)next.ArgumentList, At: next.Parent!)))
                                .Concat(
                                    nodes.OfType<PrimaryConstructorBaseTypeSyntax>()
                                         .Select(next => (Class: BaseOf(OwnerOf(next)), Arguments: (ArgumentListSyntax?)next.ArgumentList, At: (SyntaxNode)next)))
                                .Where(one => one.Class is not null)
                                .ToLookup(one => one.Class!, one => (one.Arguments ?? SyntaxFactory.ArgumentList(), one.At));

        //a new() with no known type can be a control, so it fails too
        foreach (var creation in nodes.OfType<ImplicitObjectCreationExpressionSyntax>().Where(creation => TargetType(creation) is null))
            Add(creation, "new()", null, creation);

        foreach (var (creation, made) in creations)
            if (IsOrInherits(made!, "UIElement"))
                foreach (var (name, at) in NamesOf(creation, made!).Distinct())
                    Add(creation, made!, name, at);
    }

    /// <summary>Reads the source of the client in the repo at <paramref name="root" />.</summary>
    public static IReadOnlyList<ChildControl> OfClient(string root)
        => Run(
            Directory.EnumerateFiles(Path.Combine(root, "Brigid"), "*.cs", SearchOption.AllDirectories)
                     .Select(file => (Path: Path.GetRelativePath(root, file).Replace('\\', '/'), File: file))
                     .Where(source => !source.Path.StartsWith("Brigid/obj/", StringComparison.Ordinal))
                     .Select(source => (source.Path, File.ReadAllText(source.File))));

    public static IReadOnlyList<ChildControl> Run(IEnumerable<(string Path, string Text)> sources) => new ControlScan(sources).Found;

    private void Add(BaseObjectCreationExpressionSyntax creation, string made, string? name, SyntaxNode at)
        => Found.Add(
            new ChildControl(
                OwnerOf(at),
                made,
                name,
                (name is null) && IsDecorative(creation),
                at.SyntaxTree.FilePath,
                at.GetLocation().GetLineSpan().StartLinePosition.Line + 1));

    private List<NameAt> NamesOf(BaseObjectCreationExpressionSyntax creation, string made)
    {
        var name = creation.Initializer?.Expressions.OfType<AssignmentExpressionSyntax>().FirstOrDefault(IsName)?.Right;

        return name is not null
            ? Read(name, creation, 0)
            : FromConstructor(made, creation.ArgumentList?.Arguments ?? default, creation, 0);
    }

    //the name that the class gives itself, in its constructor or in the constructor of a base class
    private List<NameAt> FromConstructor(string made, SeparatedSyntaxList<ArgumentSyntax> arguments, SyntaxNode at, int depth)
    {
        if (depth > MAX_DEPTH)
            return [(ChildControl.UNREADABLE, at)];

        var parts = Classes[made];
        var constructors = parts.SelectMany(part => part.Members).OfType<ConstructorDeclarationSyntax>().ToList();

        foreach (var constructor in constructors.Where(one => Takes(one.ParameterList, arguments)).DefaultIfEmpty(constructors.FirstOrDefault()))
        {
            var name = constructor?.DescendantNodes()
                                  .OfType<AssignmentExpressionSyntax>()
                                  .FirstOrDefault(assignment => IsName(assignment) && assignment.Parent is not InitializerExpressionSyntax)
                                  ?.Right;

            if (name is not null)
            {
                if (ParameterIndex(constructor!.ParameterList, name) is not { } index)
                    return Read(name, constructor, depth + 1).Select(one => (one.Name, at)).ToList();

                return ArgumentAt(constructor.ParameterList, arguments, index) is { } argument
                    ? Read(argument, at, depth + 1)
                    : [(ChildControl.UNREADABLE, at)];
            }

            if (constructor?.Initializer is { } next)
                return TargetOf(next) is { } target
                    ? FromBase(target, next.ArgumentList.Arguments, constructor.ParameterList, arguments, at, depth)
                    : [(null, at)];
        }

        if (BaseOf(made) is not { } parent)
            return [(null, at)];

        var primary = parts.FirstOrDefault(part => part.BaseList?.Types.FirstOrDefault() is PrimaryConstructorBaseTypeSyntax);

        return primary?.BaseList?.Types[0] is PrimaryConstructorBaseTypeSyntax { ArgumentList: { } given }
            ? FromBase(parent, given.Arguments, primary.ParameterList, arguments, at, depth)
            : FromConstructor(parent, default, at, depth + 1);
    }

    //a parameter that goes on to the base constructor is the argument of the construction
    private List<NameAt> FromBase(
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

    private List<NameAt> Read(ExpressionSyntax expression, SyntaxNode at, int depth)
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

            case IdentifierNameSyntax or MemberAccessExpressionSyntax when ConstantOf(expression, at) is { } constant:
                return [(constant, at)];

            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.NullLiteralExpression):
                return [(null, at)];

            case IdentifierNameSyntax when (depth <= MAX_DEPTH) && (HelperOf(expression, at) is { } helper):
                var names = helper.Calls
                                  .Where(call => Takes(helper.Parameters, call.Arguments.Arguments))
                                  .Select(call => (call.At, argument: ArgumentAt(helper.Parameters, call.Arguments.Arguments, helper.Index)))
                                  .Where(use => use.argument is not null)
                                  .SelectMany(use => Read(use.argument!, use.At, depth + 1))
                                  .ToList();

                return names.Count > 0 ? names : [(ChildControl.UNREADABLE, at)];

            case IdentifierNameSyntax local when (depth <= MAX_DEPTH) && (LocalOf(local, at) is { } value):
                return Read(value, at, depth + 1);

            //a value that the source computes, such as window.Id or NAMES[i]
            case MemberAccessExpressionSyntax or InvocationExpressionSyntax or ElementAccessExpressionSyntax:
                return [(expression.ToString() is "string.Empty" ? null : "*", at)];
        }

        return [(ChildControl.UNREADABLE, at)];
    }

    //a constant of the class in the expression, else of a class around the node or of a base class of one
    private string? ConstantOf(ExpressionSyntax expression, SyntaxNode at)
    {
        var name = expression is MemberAccessExpressionSyntax member ? member.Name.Identifier.Text : expression.ToString();

        var owners = expression is MemberAccessExpressionSyntax { Expression: var of }
            ? [ClassOf(of.ToString().Split('.')[^1], at)]
            : at.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Select(string? (type) => KeyOf(type));

        foreach (var owner in owners)
            for (var type = owner; type is not null; type = BaseOf(type))
                if (Constants.TryGetValue($"{type}.{name}", out var text))
                    return text;

        return null;
    }

    private static ExpressionSyntax? LocalOf(IdentifierNameSyntax name, SyntaxNode at)
        => at.Ancestors()
             .OfType<BlockSyntax>()
             .SelectMany(block => block.Statements.OfType<LocalDeclarationStatementSyntax>())
             .SelectMany(statement => statement.Declaration.Variables)
             .FirstOrDefault(one => one.Identifier.Text == name.Identifier.Text)
             ?.Initializer?.Value;

    //the method, the local function or the constructor around the node that has the parameter, and its calls
    private (ParameterListSyntax Parameters, int Index, IEnumerable<(ArgumentListSyntax Arguments, SyntaxNode At)> Calls)? HelperOf(
        ExpressionSyntax parameter,
        SyntaxNode at)
    {
        foreach (var around in at.AncestorsAndSelf())
        {
            var parameters = around switch
            {
                BaseMethodDeclarationSyntax method => method.ParameterList,
                LocalFunctionStatementSyntax local => local.ParameterList,
                TypeDeclarationSyntax type => type.ParameterList,
                _ => null
            };

            if ((parameters is null) || (ParameterIndex(parameters, parameter) is not { } index))
                continue;

            return (parameters, index, around switch
            {
                MethodDeclarationSyntax method => Calls[method.Identifier.Text].Where(call => Reaches(call.At, method)),
                LocalFunctionStatementSyntax local => Calls[local.Identifier.Text].Where(call => Reaches(call.At, local)),
                _ => Constructions[OwnerOf(around)]
            });
        }

        return null;
    }

    //a call names the class of the helper (HudText.Label), or an object, or nothing. Only a class below the helper's class
    //or in it can call with nothing, and the same for a helper that is not public
    private bool Reaches(SyntaxNode call, SyntaxNode helper)
    {
        var target = OwnerOf(helper);
        var owner = OwnerOf(call);

        if (call is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: var receiver } })
        {
            if (receiver is IdentifierNameSyntax { Identifier.Text: var text } && ClassOf(text, call) is { } named)
                return IsOrInherits(named, target);

            if (helper is MethodDeclarationSyntax method && method.Modifiers.Any(word => word.IsKind(SyntaxKind.PublicKeyword) || word.IsKind(SyntaxKind.InternalKeyword)))
                return true;
        }

        return owner.StartsWith(target + ".", StringComparison.Ordinal)
               || IsOrInherits(owner, target);
    }

    private bool IsOrInherits(string type, string ancestor)
    {
        for (var current = type; current is not null; current = BaseOf(current))
            if (current == ancestor)
                return true;

        return false;
    }

    //the class whose constructor a this(...) or a base(...) calls
    private string? TargetOf(ConstructorInitializerSyntax next)
        => next.ThisOrBaseKeyword.IsKind(SyntaxKind.ThisKeyword) ? OwnerOf(next) : BaseOf(OwnerOf(next));

    private string? BaseOf(string type)
        => Classes[type].FirstOrDefault(part => part.BaseList is not null) is { } part
            ? ClassOf(SimpleName(part.BaseList!.Types[0].Type), part.Parent ?? part)
            : null;

    //a nested class hides a class with the same name outside
    private string? ClassOf(string name, SyntaxNode at)
    {
        for (var scope = at.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault(); scope is not null; scope = scope.Parent as TypeDeclarationSyntax)
            if (Classes.Contains($"{KeyOf(scope)}.{name}"))
                return $"{KeyOf(scope)}.{name}";

        return Classes.Contains(name) ? name : null;
    }

    private static string? TypeOf(BaseObjectCreationExpressionSyntax creation)
        => creation is ObjectCreationExpressionSyntax written
            ? SimpleName(written.Type)
            : TargetType(creation) is { } type ? SimpleName(type) : null;

    //the type of a new() is the type of the variable, the property, the member or the method that it goes to
    private static TypeSyntax? TargetType(SyntaxNode creation)
        => creation.Parent switch
        {
            EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax variable } } => variable.Type,
            EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Type,
            ExpressionElementSyntax { Parent: CollectionExpressionSyntax list } => ElementOf(TargetType(list)),
            InitializerExpressionSyntax { Parent: ArrayCreationExpressionSyntax array } => array.Type.ElementType,
            InitializerExpressionSyntax { Parent: ObjectCreationExpressionSyntax list } => ElementOf(list.Type),
            ArrowExpressionClauseSyntax or ReturnStatementSyntax => ReturnType(creation.Parent),
            ConditionalExpressionSyntax or ParenthesizedExpressionSyntax or BinaryExpressionSyntax => TargetType(creation.Parent),
            AssignmentExpressionSyntax { Left: ImplicitElementAccessSyntax, Parent.Parent: ObjectCreationExpressionSyntax map } => ElementOf(map.Type),
            AssignmentExpressionSyntax { Left: ElementAccessExpressionSyntax item } => ElementOf(MemberType(item.Expression, creation)),
            AssignmentExpressionSyntax { Left: var left } => MemberType(left, creation),
            _ => null
        };

    private static TypeSyntax? ReturnType(SyntaxNode body)
        => body.Ancestors()
               .Select(
                   around => around switch
                   {
                       MethodDeclarationSyntax method => method.ReturnType,
                       LocalFunctionStatementSyntax local => local.ReturnType,
                       PropertyDeclarationSyntax property => property.Type,
                       _ => null
                   })
               .FirstOrDefault(type => type is not null);

    //of a list, an array or the values of a dictionary
    private static TypeSyntax? ElementOf(TypeSyntax? type)
        => type switch
        {
            NullableTypeSyntax nullable => ElementOf(nullable.ElementType),
            ArrayTypeSyntax array => array.ElementType,
            GenericNameSyntax { TypeArgumentList.Arguments: var arguments } => arguments[^1],
            _ => null
        };

    private static TypeSyntax? MemberType(ExpressionSyntax target, SyntaxNode at)
    {
        var name = target.ToString();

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

    private static string SimpleName(TypeSyntax type)
        => type switch
        {
            NullableTypeSyntax nullable => SimpleName(nullable.ElementType),
            QualifiedNameSyntax name => SimpleName(name.Right),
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
