using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TanitakaTech.NestedDIContainer.Generator
{
    [Generator]
    public sealed class InjectionGenerator : IIncrementalGenerator
    {
        private const string RuntimeNamespace = "TanitakaTech.NestedDIContainer.Runtime.";
        private const string Required = RuntimeNamespace + "InjectAttribute";
        private const string Optional = RuntimeNamespace + "InjectOptionalAttribute";

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var targets = context.SyntaxProvider.ForAttributeWithMetadataName(
                RuntimeNamespace + "GenerateInjectionAttribute",
                (node, _) => node is ClassDeclarationSyntax,
                (syntax, _) => (INamedTypeSymbol)syntax.TargetSymbol);
            context.RegisterSourceOutput(targets, Generate);
        }

        private static void Generate(SourceProductionContext context, INamedTypeSymbol target)
        {
            if (target.ContainingType != null || target.Arity != 0 || target.IsStatic ||
                target.IsAbstract || target.DeclaringSyntaxReferences.Length != 1 ||
                !(target.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken) is ClassDeclarationSyntax declaration) ||
                !declaration.Modifiers.Any(SyntaxKind.PartialKeyword) ||
                declaration.Modifiers.Any(token => token.ValueText == "file") ||
                declaration.Members.OfType<EventFieldDeclarationSyntax>().Any(member => member.AttributeLists.Count != 0) ||
                target.Interfaces.Any(type =>
                    type.ToDisplayString() == RuntimeNamespace + "IGeneratedInjection" ||
                    type.ToDisplayString() == RuntimeNamespace + "IGeneratedMemberInjection"))
            {
                return;
            }

            var useReflectionPlan = NeedsReflectionPlan(target);
            var assignments = new List<(int group, int position, string name, string code)>();
            foreach (var member in target.GetMembers())
            {
                var attributes = member.GetAttributes().Where(IsInjectionAttribute).ToArray();
                if (attributes.Length == 0 || member.IsStatic)
                {
                    continue;
                }

                // Custom attributes, backing fields, and ambiguous attributes use the full reflection path.
                if (attributes.Length != 1 || member.IsImplicitlyDeclared ||
                    member.DeclaringSyntaxReferences.Length != 1)
                {
                    return;
                }

                var attributeName = attributes[0].AttributeClass.ToDisplayString();
                if (attributeName != Required && attributeName != Optional)
                {
                    return;
                }

                var field = member as IFieldSymbol;
                var property = member as IPropertySymbol;
                ITypeSymbol type;
                if (field != null && !field.IsReadOnly && !field.IsFixedSizeBuffer)
                {
                    type = field.Type;
                }
                else if (property != null && !property.IsIndexer && !property.IsOverride &&
                         property.ExplicitInterfaceImplementations.Length == 0 &&
                         property.SetMethod != null && !property.SetMethod.IsInitOnly)
                {
                    type = property.Type;
                }
                else
                {
                    return;
                }

                // The reflection binder also converts some value types. Keep those conversions on the fallback.
                if (!type.IsReferenceType || type.TypeKind == TypeKind.Dynamic)
                {
                    return;
                }

                var position = member.DeclaringSyntaxReferences[0].Span.Start;
                var optional = attributeName == Optional;
                var group = (field == null ? 2 : 0) + (optional ? 1 : 0);
                var typeName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                var resolve = optional ? "ResolveOptional" : "ResolveRequired";
                var local = "dependency" + assignments.Count;
                var assignment = $"this.@{member.Name} = {local};";
                if (property != null)
                {
                    assignment = "try { " + assignment +
                        " } catch (global::System.Exception error) { throw new global::System.Reflection.TargetInvocationException(error); }";
                }

                assignments.Add((group, position, member.Name,
                    $"var {local} = global::{RuntimeNamespace}GeneratedDependency.{resolve}<{typeName}>(scope);\n" + assignment));
            }

            if (assignments.Count == 0)
            {
                return;
            }

            var source = new StringBuilder("// <auto-generated/>\n#nullable disable\n");
            if (!target.ContainingNamespace.IsGlobalNamespace)
            {
                source.AppendLine($"namespace {target.ContainingNamespace.ToDisplayString()} {{");
            }

            var contract = "global::" + RuntimeNamespace + (useReflectionPlan ? "IGeneratedMemberInjection" : "IGeneratedInjection");
            source.AppendLine($"partial class @{target.Name} : {contract} {{");
            if (useReflectionPlan)
            {
                source.AppendLine($"bool {contract}.TryInjectMember(global::TanitakaTech.NestedDIContainer.ScopeContainer scope, global::System.Type runtimeType, global::System.Type declaringType, string name, bool isProperty, bool optional) {{");
                source.AppendLine($"if (runtimeType != typeof(@{target.Name}) || declaringType != runtimeType) return false;");
                source.AppendLine("switch (name, isProperty, optional) {");
                foreach (var assignment in assignments)
                {
                    var isProperty = assignment.group >= 2 ? "true" : "false";
                    var isOptional = assignment.group % 2 == 1 ? "true" : "false";
                    source.AppendLine($"case ({SymbolDisplay.FormatLiteral(assignment.name, true)}, {isProperty}, {isOptional}): {{");
                    source.AppendLine(assignment.code);
                    source.AppendLine("return true; }");
                }
                source.AppendLine("default: return false; } } }");
            }
            else
            {
                source.AppendLine($"bool {contract}.TryInject(global::TanitakaTech.NestedDIContainer.ScopeContainer scope, global::System.Type runtimeType) {{");
                source.AppendLine($"if (runtimeType != typeof(@{target.Name})) return false;");
                foreach (var assignment in assignments.OrderBy(item => item.group).ThenBy(item => item.position))
                {
                    source.AppendLine(assignment.code);
                }

                source.AppendLine("return true; } }");
            }
            if (!target.ContainingNamespace.IsGlobalNamespace)
            {
                source.AppendLine("}");
            }

            var hintName = Convert.ToBase64String(Encoding.UTF8.GetBytes(target.ToDisplayString()))
                .Replace('/', '_').Replace('+', '-').TrimEnd('=');
            context.AddSource(hintName + ".Injection.g.cs", source.ToString());
        }

        private static bool NeedsReflectionPlan(INamedTypeSymbol target)
        {
            for (var current = target.BaseType; current != null; current = current.BaseType)
            {
                if (current.SpecialType == SpecialType.System_Object)
                {
                    return false;
                }

                // UnityEngine cannot depend on the container package.
                if (current.ContainingAssembly.Name == "UnityEngine.CoreModule" &&
                    current.ToDisplayString() == "UnityEngine.MonoBehaviour")
                {
                    return false;
                }

                if (!SymbolEqualityComparer.Default.Equals(current.ContainingAssembly, target.ContainingAssembly) ||
                    current.GetMembers().Any(member => member.GetAttributes().Any(IsInjectionAttribute)))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsInjectionAttribute(AttributeData attribute)
        {
            for (var type = attribute.AttributeClass; type != null; type = type.BaseType)
            {
                var name = type.ToDisplayString();
                if (name == Required || name == Optional)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
