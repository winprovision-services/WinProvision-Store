using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace WinProvision.LiteralPolicy.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DocumentedLiteralAnalyzer : DiagnosticAnalyzer
{
    public const string LiteralRuleId = "WPL001";
    public const string SourceRuleId = "WPL002";
    public const string SuppressionRuleId = "WPL003";
    public const string DecisionCompletenessRuleId = "WPL004";

    private static readonly DiagnosticDescriptor LiteralRule = new(
        LiteralRuleId, "Text literal outside documented table",
        "Text literal must be moved to a type marked with DocumentedTable and an official source",
        "Architecture", DiagnosticSeverity.Error, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor SourceRule = new(
        SourceRuleId, "Documented table source is missing or unofficial",
        "DocumentedTable.Source must be an official Microsoft or microsoft/winget-cli URL",
        "Architecture", DiagnosticSeverity.Error, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor SuppressionRule = new(
        SuppressionRuleId, "Analyzer suppression is forbidden",
        "Warning suppressions are prohibited in modules, contracts, and orchestration",
        "Architecture", DiagnosticSeverity.Error, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor DecisionCompletenessRule = new(
        DecisionCompletenessRuleId, "Decision table is incomplete",
        "Decision table does not cover enum member '{0}'",
        "Architecture", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [LiteralRule, SourceRule, SuppressionRule, DecisionCompletenessRule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeStringLiteral, SyntaxKind.StringLiteralExpression);
        context.RegisterSyntaxNodeAction(AnalyzeInterpolatedText, SyntaxKind.InterpolatedStringExpression);
        context.RegisterSyntaxNodeAction(AnalyzeAttribute, SyntaxKind.Attribute);
        context.RegisterSyntaxTreeAction(AnalyzePragma);
    }

    private static void AnalyzeStringLiteral(SyntaxNodeAnalysisContext context)
    {
        var literal = (LiteralExpressionSyntax)context.Node;
        if (literal.Token.Value is not string value || value.Length == 0) return;
        if (IsInDocumentedTable(literal, context.SemanticModel, context.CancellationToken)) return;
        context.ReportDiagnostic(Diagnostic.Create(LiteralRule, literal.GetLocation()));
    }

    private static void AnalyzeInterpolatedText(SyntaxNodeAnalysisContext context)
    {
        var expression = (InterpolatedStringExpressionSyntax)context.Node;
        if (!expression.Contents.OfType<InterpolatedStringTextSyntax>().Any(part => part.TextToken.ValueText.Length > 0)) return;
        if (IsInDocumentedTable(expression, context.SemanticModel, context.CancellationToken)) return;
        context.ReportDiagnostic(Diagnostic.Create(LiteralRule, expression.GetLocation()));
    }

    private static bool IsInDocumentedTable(SyntaxNode node, SemanticModel model, CancellationToken token)
    {
        TypeDeclarationSyntax? declaration = node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        if (declaration is null) return false;
        INamedTypeSymbol? symbol = model.GetDeclaredSymbol(declaration, token);
        return symbol?.GetAttributes().Any(attribute =>
            attribute.AttributeClass?.ToDisplayString() == "WinProvision.LiteralPolicy.DocumentedTableAttribute") == true;
    }

    private static void AnalyzeAttribute(SyntaxNodeAnalysisContext context)
    {
        var attribute = (AttributeSyntax)context.Node;
        if (attribute.Name.ToString().EndsWith("ExhaustiveDecisionTable", StringComparison.Ordinal)
            || attribute.Name.ToString().EndsWith("ExhaustiveDecisionTableAttribute", StringComparison.Ordinal))
        {
            AnalyzeDecisionTable(context, attribute);
            return;
        }
        if (attribute.Name.ToString().EndsWith("SuppressMessage", StringComparison.Ordinal)
            || attribute.Name.ToString().EndsWith("UnconditionalSuppressMessage", StringComparison.Ordinal))
        {
            context.ReportDiagnostic(Diagnostic.Create(SuppressionRule, attribute.GetLocation()));
            return;
        }

        if (!attribute.Name.ToString().EndsWith("DocumentedTable", StringComparison.Ordinal)
            && !attribute.Name.ToString().EndsWith("DocumentedTableAttribute", StringComparison.Ordinal)) return;
        string? source = attribute.ArgumentList?.Arguments.FirstOrDefault()?.Expression
            .ToString().Trim('"');
        if (!IsOfficialSource(source))
            context.ReportDiagnostic(Diagnostic.Create(SourceRule, attribute.GetLocation()));
    }

    private static void AnalyzeDecisionTable(SyntaxNodeAnalysisContext context, AttributeSyntax attribute)
    {
        MethodDeclarationSyntax? method = attribute.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        TypeOfExpressionSyntax? typeExpression = attribute.ArgumentList?.Arguments
            .Select(argument => argument.Expression).OfType<TypeOfExpressionSyntax>().FirstOrDefault();
        if (method is null || typeExpression is null) return;
        if (context.SemanticModel.GetTypeInfo(typeExpression.Type, context.CancellationToken).Type is not INamedTypeSymbol enumType
            || enumType.TypeKind != TypeKind.Enum) return;
        SwitchExpressionSyntax? decision = method.DescendantNodes().OfType<SwitchExpressionSyntax>().FirstOrDefault();
        if (decision is null) return;

        var covered = decision.DescendantNodes().OfType<ConstantPatternSyntax>()
            .Select(pattern => context.SemanticModel.GetSymbolInfo(pattern.Expression, context.CancellationToken).Symbol)
            .OfType<IFieldSymbol>()
            .Where(field => SymbolEqualityComparer.Default.Equals(field.ContainingType, enumType))
            .Select(field => field.Name).ToHashSet(StringComparer.Ordinal);

        foreach (IFieldSymbol member in enumType.GetMembers().OfType<IFieldSymbol>()
                     .Where(field => field.HasConstantValue && !field.IsImplicitlyDeclared))
        {
            if (!covered.Contains(member.Name))
                context.ReportDiagnostic(Diagnostic.Create(DecisionCompletenessRule,
                    method.Identifier.GetLocation(), member.Name));
        }
    }

    private static void AnalyzePragma(SyntaxTreeAnalysisContext context)
    {
        foreach (PragmaWarningDirectiveTriviaSyntax directive in context.Tree.GetRoot(context.CancellationToken)
                     .DescendantTrivia(descendIntoTrivia: true).Select(trivia => trivia.GetStructure())
                     .OfType<PragmaWarningDirectiveTriviaSyntax>())
        {
            if (directive.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword))
                context.ReportDiagnostic(Diagnostic.Create(SuppressionRule, directive.GetLocation()));
        }
    }

    private static bool IsOfficialSource(string? source)
    {
        if (!Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps) return false;
        if (uri.Host.Equals("learn.microsoft.com", StringComparison.OrdinalIgnoreCase)) return true;
        return uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            && (uri.AbsolutePath.StartsWith("/microsoft/winget-cli/", StringComparison.OrdinalIgnoreCase)
                || uri.AbsolutePath.StartsWith("/MicrosoftDocs/", StringComparison.OrdinalIgnoreCase));
    }
}
