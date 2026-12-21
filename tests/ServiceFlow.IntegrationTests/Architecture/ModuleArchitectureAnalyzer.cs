using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace ServiceFlow.IntegrationTests.Architecture;

internal static class ModuleArchitectureAnalyzer
{
    private static readonly HashSet<string> Modules = new(StringComparer.Ordinal)
    {
        "Authentication",
        "Customers",
        "Equipment",
        "Operations",
        "ServiceRequests",
        "WorkOrders",
        "Scheduling",
        "Parts",
        "Integrations",
        "Notifications",
        "Reporting",
        "Audit"
    };

    private static readonly string[] ForbiddenDependencyPrefixes =
    {
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "System.Net.Http",
        "Microsoft.Extensions.DependencyInjection"
    };

    private static readonly HashSet<string> BclAssemblyNames = new(StringComparer.Ordinal)
    {
        typeof(object).Assembly.GetName().Name!,
        typeof(System.Linq.Enumerable).Assembly.GetName().Name!,
        typeof(System.Collections.Generic.List<>).Assembly.GetName().Name!,
        typeof(System.Threading.Tasks.Task).Assembly.GetName().Name!,
        typeof(System.Text.RegularExpressions.Regex).Assembly.GetName().Name!,
        typeof(System.Collections.ObjectModel.ObservableCollection<>).Assembly.GetName().Name!,
        typeof(System.ComponentModel.INotifyPropertyChanged).Assembly.GetName().Name!,
        "System.Runtime",
        "netstandard"
    };

    public static IReadOnlyList<string> AnalyzeAssemblies(IEnumerable<Assembly> assemblies)
    {
        var assemblyArray = assemblies.ToArray();
        var violations = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var assembly in assemblyArray)
        {
            var name = assembly.GetName().Name;
            if (name is not ("ServiceFlow.Domain" or "ServiceFlow.Application" or "ServiceFlow.Api"))
            {
                continue;
            }

            if (name is not "ServiceFlow.Api")
            {
                foreach (var reference in assembly.GetReferencedAssemblies())
                {
                    var referenceName = reference.Name;
                    if (referenceName is null)
                    {
                        continue;
                    }

                    if (ForbiddenDependencyPrefixes.Any(prefix =>
                            referenceName == prefix ||
                            referenceName.StartsWith(prefix + ".", StringComparison.Ordinal)))
                    {
                        violations.Add($"{name} references assembly {referenceName}");
                    }
                }
            }

            foreach (var violation in AnalyzeAssemblyIl(assembly.Location, true, name))
            {
                violations.Add(violation);
            }
        }

        foreach (var violation in AnalyzeTypes(assemblyArray.SelectMany(GetLoadableTypes), true))
        {
            violations.Add(violation);
        }

        return violations.ToList();
    }

    public static IReadOnlyList<string> AnalyzeTypes(IEnumerable<Type> types, bool enforceAssemblyOwnership = false)
    {
        var violations = new SortedSet<string>(StringComparer.Ordinal);
        var edges = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (var type in types)
        {
            if (IsCompilerGeneratedType(type.Namespace, type.Name))
            {
                continue;
            }

            var assemblyName = type.Assembly.GetName().Name;
            ValidateSourceType(type.Namespace, assemblyName, assemblyName ?? "<unknown>", enforceAssemblyOwnership, violations);

            var resolvedSource = assemblyName == "ServiceFlow.Api"
                ? new NamespaceInfo("Api", string.Empty, false)
                : Parse(type.Namespace);

            if (resolvedSource is not { } source)
            {
                continue;
            }

            if (source.IsUnknown)
            {
                violations.Add($"Unknown namespace: {type.Namespace}");
                continue;
            }

            foreach (var target in GetReferencedTypes(type))
            {
                if (IsForbiddenFramework(target.Namespace, source))
                {
                    violations.Add($"{Describe(source)} uses forbidden {target.FullName}");
                }

                if (Parse(target.Namespace) is not { } targetInfo)
                {
                    if (IsRestrictedSource(source) && !IsBclAssembly(target.Assembly.GetName().Name))
                    {
                        violations.Add($"{Describe(source)} references external {target.Assembly.GetName().Name ?? "<unknown>"} via {type.FullName}->{target.FullName}");
                    }

                    continue;
                }

                if (enforceAssemblyOwnership)
                {
                    ValidateTargetType(targetInfo, target.Assembly.GetName().Name, $"{type.FullName}->{target.FullName}", violations);
                }

                if (targetInfo.IsUnknown)
                {
                    violations.Add($"{Describe(source)} references unknown namespace {target.Namespace} via {type.FullName}->{target.FullName}");
                    continue;
                }

                ValidateReference(source, targetInfo, $"{type.FullName}->{target.FullName}", violations);
                AddApplicationEdge(edges, source, targetInfo);
            }
        }

        AddCycleViolations(edges, violations);
        return violations.ToList();
    }

    public static IReadOnlyList<string> AnalyzeAssemblyIl(
        string assemblyPath,
        bool enforceAssemblyOwnership = false,
        string? expectedAssemblyName = null)
    {
        var violations = new SortedSet<string>(StringComparer.Ordinal);
        var edges = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        using var assembly = AssemblyDefinition.ReadAssembly(assemblyPath);
        var actualAssemblyName = assembly.Name.Name;
        var effectiveAssemblyName = expectedAssemblyName ?? actualAssemblyName;

        foreach (var type in assembly.MainModule.Types.SelectMany(AllTypes))
        {
            if (IsCompilerGeneratedType(type.Namespace, type.Name))
            {
                continue;
            }

            ValidateSourceType(type.Namespace, actualAssemblyName, effectiveAssemblyName, enforceAssemblyOwnership, violations);

            var resolvedSource = effectiveAssemblyName == "ServiceFlow.Api"
                ? new NamespaceInfo("Api", string.Empty, false)
                : Parse(type.Namespace);

            if (resolvedSource is not { } source)
            {
                continue;
            }

            if (source.IsUnknown)
            {
                violations.Add($"Unknown namespace: {type.Namespace}");
                continue;
            }

            foreach (var genericParameter in type.GenericParameters)
            {
                foreach (var constraint in genericParameter.Constraints)
                {
                    AnalyzeIlReference(
                        source,
                        constraint.ConstraintType,
                        $"{type.FullName} generic constraint->{constraint.ConstraintType.FullName}",
                        violations,
                        edges,
                        enforceAssemblyOwnership);
                }
            }

            foreach (var method in type.Methods)
            {
                foreach (var genericParameter in method.GenericParameters)
                {
                    foreach (var constraint in genericParameter.Constraints)
                    {
                        AnalyzeIlReference(
                            source,
                            constraint.ConstraintType,
                            $"{type.FullName}.{method.Name} generic constraint->{constraint.ConstraintType.FullName}",
                            violations,
                            edges,
                            enforceAssemblyOwnership);
                    }
                }

                if (!method.HasBody)
                {
                    continue;
                }

                foreach (var instruction in method.Body.Instructions)
                {
                    foreach (var target in GetIlTargetTypes(instruction.Operand))
                    {
                        AnalyzeIlReference(
                            source,
                            target,
                            $"{type.FullName}.{method.Name}->{target.FullName}",
                            violations,
                            edges,
                            enforceAssemblyOwnership);
                    }
                }
            }
        }

        AddCycleViolations(edges, violations);
        return violations.ToList();
    }

    private static void AnalyzeIlReference(
        NamespaceInfo source,
        TypeReference target,
        string evidence,
        ISet<string> violations,
        Dictionary<string, HashSet<string>> edges,
        bool enforceAssemblyOwnership)
    {
        if (IsForbiddenFramework(target.Namespace, source))
        {
            violations.Add($"{Describe(source)} uses forbidden {target.FullName} via {evidence}");
        }

        if (Parse(target.Namespace) is not { } targetInfo)
        {
            var assemblyName = GetIlAssemblyName(target);
            if (IsRestrictedSource(source) && !IsBclAssembly(assemblyName))
            {
                violations.Add($"{Describe(source)} references external {assemblyName ?? "<unknown>"} via {evidence}");
            }

            return;
        }

        if (enforceAssemblyOwnership)
        {
            ValidateTargetType(targetInfo, GetIlAssemblyName(target), evidence, violations);
        }

        if (targetInfo.IsUnknown)
        {
            violations.Add($"{Describe(source)} references unknown namespace {target.Namespace} via {evidence}");
            return;
        }

        ValidateReference(source, targetInfo, evidence, violations);
        AddApplicationEdge(edges, source, targetInfo);
    }

    private static bool IsCompilerGeneratedType(string? namespaceName, string name) =>
        string.IsNullOrEmpty(namespaceName) ||
        name.StartsWith("<", StringComparison.Ordinal) ||
        namespaceName is "Microsoft.CodeAnalysis" or "System.Runtime.CompilerServices" ||
        (namespaceName?.StartsWith("Microsoft.CodeAnalysis.", StringComparison.Ordinal) ?? false);

    private static void ValidateSourceType(
        string? namespaceName,
        string? actualAssemblyName,
        string expectedAssemblyName,
        bool enforceAssemblyOwnership,
        ISet<string> violations)
    {
        if (!enforceAssemblyOwnership)
        {
            return;
        }

        if (expectedAssemblyName is "ServiceFlow.Domain" or "ServiceFlow.Application")
        {
            var prefix = expectedAssemblyName + ".";
            if (namespaceName is null || !namespaceName.StartsWith(prefix, StringComparison.Ordinal))
            {
                violations.Add($"{expectedAssemblyName} assembly contains type with namespace {namespaceName ?? "<null>"}");
            }
        }

        if (namespaceName is not null &&
            namespaceName.StartsWith("ServiceFlow.Domain.", StringComparison.Ordinal) &&
            actualAssemblyName != "ServiceFlow.Domain")
        {
            violations.Add($"Namespace {namespaceName} owned by ServiceFlow.Domain, actual assembly {actualAssemblyName ?? "<unknown>"}");
        }

        if (namespaceName is not null &&
            namespaceName.StartsWith("ServiceFlow.Application.", StringComparison.Ordinal) &&
            actualAssemblyName != "ServiceFlow.Application")
        {
            violations.Add($"Namespace {namespaceName} owned by ServiceFlow.Application, actual assembly {actualAssemblyName ?? "<unknown>"}");
        }
    }

    private static void ValidateTargetType(
        NamespaceInfo target,
        string? actualAssemblyName,
        string evidence,
        ISet<string> violations)
    {
        var expectedAssemblyName = target.Layer switch
        {
            "Domain" or "SharedKernel" => "ServiceFlow.Domain",
            "Application" or "ApplicationAbstractions" or "ApplicationCommon" => "ServiceFlow.Application",
            _ => null
        };

        if (expectedAssemblyName is not null &&
            !string.Equals(expectedAssemblyName, actualAssemblyName, StringComparison.Ordinal))
        {
            violations.Add($"Namespace {Describe(target)} expected in {expectedAssemblyName}, actual {actualAssemblyName ?? "<unknown>"} via {evidence}");
        }
    }

    private static bool IsRestrictedSource(NamespaceInfo source) =>
        source.Layer is "SharedKernel" or "ApplicationAbstractions" or "ApplicationCommon";

    private static bool IsBclAssembly(string? assemblyName) =>
        assemblyName is not null && BclAssemblyNames.Contains(assemblyName);

    private static string? GetIlAssemblyName(TypeReference target)
    {
        if (target is TypeSpecification specification)
        {
            return GetIlAssemblyName(specification.ElementType);
        }

        return target.Scope switch
        {
            AssemblyNameReference assemblyReference => assemblyReference.Name,
            ModuleDefinition moduleDefinition => moduleDefinition.Assembly?.Name.Name,
            _ => null
        };
    }

    private static void ValidateReference(
        NamespaceInfo source,
        NamespaceInfo target,
        string evidence,
        ISet<string> violations)
    {
        if (source.IsUnknown || target.IsUnknown)
        {
            return;
        }

        var sourceName = Describe(source);
        var targetName = Describe(target);

        if (source.Layer == "SharedKernel")
        {
            if (target.Layer != "SharedKernel")
            {
                violations.Add($"{sourceName} references {targetName} via {evidence}");
            }

            return;
        }

        if (source.Layer == "ApplicationAbstractions")
        {
            if (target.Layer is not ("ApplicationAbstractions" or "SharedKernel"))
            {
                violations.Add($"{sourceName} references {targetName} via {evidence}");
            }

            return;
        }

        if (source.Layer == "ApplicationCommon")
        {
            if (target.Layer is not ("ApplicationCommon" or "ApplicationAbstractions" or "SharedKernel"))
            {
                violations.Add($"{sourceName} references {targetName} via {evidence}");
            }

            return;
        }

        if (source.Layer == "Domain")
        {
            if (target.Layer == "Domain" && target.Module != source.Module)
            {
                violations.Add($"{sourceName} references {targetName} via {evidence}");
            }
            else if (target.Layer is "Application" or "Infrastructure" or "Integration" or "Api")
            {
                violations.Add($"{sourceName} references {targetName} via {evidence}");
            }

            return;
        }

        if (source.Layer == "Api")
        {
            if (target.Layer is "Domain" or "SharedKernel")
            {
                violations.Add($"{sourceName} references {targetName} via {evidence}");
            }

            return;
        }

        if (source.Layer != "Application")
        {
            return;
        }

        if (target.Layer == "Domain" && target.Module != source.Module)
        {
            violations.Add($"{sourceName} references {targetName} via {evidence}");
        }
        else if (target.Layer == "Application" && target.Module != source.Module && !target.IsContracts)
        {
            violations.Add($"{sourceName} references {targetName} via {evidence}");
        }
        else if (target.Layer is "Infrastructure" or "Integration" or "Api")
        {
            violations.Add($"{sourceName} references {targetName} via {evidence}");
        }
    }

    private static bool IsForbiddenFramework(string? targetNamespace, NamespaceInfo source)
    {
        if (source.Layer is not ("Domain" or "Application" or "SharedKernel" or "ApplicationAbstractions" or "ApplicationCommon") || targetNamespace is null)
        {
            return false;
        }

        return ForbiddenDependencyPrefixes.Any(prefix =>
            targetNamespace == prefix ||
            targetNamespace.StartsWith(prefix + ".", StringComparison.Ordinal));
    }

    private static NamespaceInfo? Parse(string? namespaceName)
    {
        if (string.IsNullOrEmpty(namespaceName))
        {
            return null;
        }

        var parts = namespaceName.Split('.');
        if (parts.Length < 2 || parts[0] != "ServiceFlow")
        {
            return null;
        }

        if (parts[1] == "Infrastructure")
        {
            return new NamespaceInfo("Infrastructure", string.Empty, false);
        }

        if (parts[1] == "Integration")
        {
            return new NamespaceInfo("Integration", string.Empty, false);
        }

        if (parts[1] == "Api")
        {
            return new NamespaceInfo("Api", string.Empty, false);
        }

        if (parts.Length == 2 && parts[1] is "Domain" or "Application")
        {
            return new NamespaceInfo(parts[1], string.Empty, false, true);
        }

        if (parts.Length < 3)
        {
            return null;
        }

        if (parts[1] == "Domain")
        {
            if (parts[2] == "SharedKernel")
            {
                return new NamespaceInfo("SharedKernel", string.Empty, false);
            }

            if (!Modules.Contains(parts[2]))
            {
                return new NamespaceInfo("Domain", parts[2], false, true);
            }

            return new NamespaceInfo("Domain", parts[2], false);
        }

        if (parts[1] == "Application")
        {
            if (parts[2] == "Abstractions")
            {
                return new NamespaceInfo("ApplicationAbstractions", string.Empty, false);
            }

            if (parts[2] == "Common")
            {
                return new NamespaceInfo("ApplicationCommon", string.Empty, false);
            }

            if (!Modules.Contains(parts[2]))
            {
                return new NamespaceInfo("Application", parts[2], false, true);
            }

            var isContracts = parts.Length >= 4 && parts[3] == "Contracts";
            return new NamespaceInfo("Application", parts[2], isContracts);
        }

        return null;
    }

    private static IEnumerable<Type> GetReferencedTypes(Type type)
    {
        var types = new HashSet<Type>();

        void Add(Type? candidate)
        {
            if (candidate is null)
            {
                return;
            }

            if (candidate.IsGenericParameter)
            {
                if (!types.Add(candidate))
                {
                    return;
                }

                foreach (var constraint in candidate.GetGenericParameterConstraints())
                {
                    Add(constraint);
                }

                return;
            }

            if (!types.Add(candidate))
            {
                return;
            }

            foreach (var argument in candidate.GetGenericArguments())
            {
                Add(argument);
            }

            if (candidate.HasElementType)
            {
                Add(candidate.GetElementType());
            }
        }

        Add(type.BaseType);

        foreach (var argument in type.GetGenericArguments())
        {
            Add(argument);
        }

        foreach (var @interface in type.GetInterfaces())
        {
            Add(@interface);
        }

        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
                                   BindingFlags.Instance | BindingFlags.Static |
                                   BindingFlags.DeclaredOnly;

        foreach (var field in type.GetFields(flags))
        {
            Add(field.FieldType);
        }

        foreach (var property in type.GetProperties(flags))
        {
            Add(property.PropertyType);
        }

        foreach (var method in type.GetMethods(flags))
        {
            Add(method.ReturnType);

            foreach (var parameter in method.GetParameters())
            {
                Add(parameter.ParameterType);
            }

            foreach (var argument in method.GetGenericArguments())
            {
                Add(argument);
            }
        }

        foreach (var constructor in type.GetConstructors(flags))
        {
            foreach (var parameter in constructor.GetParameters())
            {
                Add(parameter.ParameterType);
            }
        }

        return types;
    }

    private static IEnumerable<TypeReference> GetIlTargetTypes(object? operand)
    {
        switch (operand)
        {
            case TypeReference type:
                foreach (var reference in ExpandType(type))
                {
                    yield return reference;
                }

                break;

            case MethodReference method:
                if (method is GenericInstanceMethod genericMethod)
                {
                    foreach (var argument in genericMethod.GenericArguments)
                    {
                        foreach (var reference in ExpandType(argument))
                        {
                            yield return reference;
                        }
                    }
                }

                foreach (var reference in ExpandType(method.DeclaringType))
                {
                    yield return reference;
                }

                foreach (var reference in ExpandType(method.ReturnType))
                {
                    yield return reference;
                }

                foreach (var parameter in method.Parameters)
                {
                    foreach (var reference in ExpandType(parameter.ParameterType))
                    {
                        yield return reference;
                    }
                }

                break;

            case FieldReference field:
                foreach (var reference in ExpandType(field.DeclaringType))
                {
                    yield return reference;
                }

                foreach (var reference in ExpandType(field.FieldType))
                {
                    yield return reference;
                }

                break;
        }
    }

    private static IEnumerable<TypeReference> ExpandType(TypeReference? type)
    {
        if (type is null)
        {
            yield break;
        }

        yield return type;

        if (type is GenericInstanceType generic)
        {
            foreach (var argument in generic.GenericArguments)
            {
                foreach (var reference in ExpandType(argument))
                {
                    yield return reference;
                }
            }

            yield break;
        }

        if (type is TypeSpecification specification)
        {
            foreach (var reference in ExpandType(specification.ElementType))
            {
                yield return reference;
            }
        }
    }

    private static IEnumerable<TypeDefinition> AllTypes(TypeDefinition type)
    {
        yield return type;

        foreach (var nested in type.NestedTypes)
        {
            foreach (var nestedType in AllTypes(nested))
            {
                yield return nestedType;
            }
        }
    }

    private static void AddApplicationEdge(
        Dictionary<string, HashSet<string>> edges,
        NamespaceInfo source,
        NamespaceInfo target)
    {
        if (source.Layer == "Application" &&
            target.Layer == "Application" &&
            source.Module != target.Module)
        {
            AddEdge(edges, source.Module, target.Module);
        }
    }

    private static void AddEdge(Dictionary<string, HashSet<string>> edges, string from, string to)
    {
        if (from == to)
        {
            return;
        }

        if (!edges.TryGetValue(from, out var targets))
        {
            targets = new HashSet<string>(StringComparer.Ordinal);
            edges[from] = targets;
        }

        targets.Add(to);
    }

    private static void AddCycleViolations(Dictionary<string, HashSet<string>> edges, ISet<string> violations)
    {
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var path = new List<string>();

        foreach (var node in edges.Keys)
        {
            Visit(node);
        }

        void Visit(string node)
        {
            if (visited.Contains(node))
            {
                return;
            }

            if (!visiting.Add(node))
            {
                var index = path.IndexOf(node);
                var cycle = index >= 0
                    ? path.Skip(index).Append(node)
                    : path.Append(node);

                violations.Add("Cycle: " + string.Join(" -> ", cycle));
                return;
            }

            path.Add(node);

            if (edges.TryGetValue(node, out var targets))
            {
                foreach (var target in targets)
                {
                    Visit(target);
                }
            }

            path.RemoveAt(path.Count - 1);
            visiting.Remove(node);
            visited.Add(node);
        }
    }

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.OfType<Type>();
        }
    }

    private static string Describe(NamespaceInfo info) =>
        string.IsNullOrEmpty(info.Module) ? info.Layer : $"{info.Layer}.{info.Module}";

    private readonly record struct NamespaceInfo(
        string Layer,
        string Module,
        bool IsContracts,
        bool IsUnknown = false);
}
