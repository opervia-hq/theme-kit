using System.Reflection;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>AGENTS.md §2.8: Fluid stays behind <see cref="ITemplateEngine"/>.</summary>
public class ArchitectureTests
{
    private static readonly string[] EngineAssemblies = ["Fluid", "Parlot"];

    private static bool IsEngineType(Type type) =>
        EngineAssemblies.Contains(type.Assembly.GetName().Name)
        || (type.IsGenericType && type.GetGenericArguments().Any(IsEngineType))
        || (type.HasElementType && IsEngineType(type.GetElementType()!));

    [TestCase(typeof(Problem), TestName = "Public_API_has_no_engine_types(Format)")]
    [TestCase(typeof(ThemeRenderer), TestName = "Public_API_has_no_engine_types(Rendering)")]
    public void Public_API_has_no_engine_types(Type assemblyMarker)
    {
        var leaks = new List<string>();
        foreach (var type in assemblyMarker.Assembly.GetExportedTypes())
        {
            foreach (var used in new[] { type.BaseType }.Concat(type.GetInterfaces()).OfType<Type>())
            {
                if (IsEngineType(used)) leaks.Add($"{type.Name} : {used.Name}");
            }

            foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                var signature = member switch
                {
                    MethodBase method => method.GetParameters().Select(p => p.ParameterType).Append((method as MethodInfo)?.ReturnType ?? typeof(void)),
                    PropertyInfo property => [property.PropertyType],
                    FieldInfo field => [field.FieldType],
                    EventInfo e => [e.EventHandlerType!],
                    _ => [],
                };

                foreach (var used in signature.Where(IsEngineType))
                {
                    leaks.Add($"{type.Name}.{member.Name} uses {used.FullName}");
                }
            }
        }

        Assert.That(leaks, Is.Empty);
    }

    [TestCase(typeof(Problem), TestName = "Does_not_reference_the_engine(Format)")]
    [TestCase(typeof(ArchitectureTests), TestName = "Does_not_reference_the_engine(Tests)")]
    public void Does_not_reference_the_engine(Type assemblyMarker)
    {
        var references = assemblyMarker.Assembly.GetReferencedAssemblies().Select(a => a.Name);
        Assert.That(references, Has.None.AnyOf(EngineAssemblies));
    }

    [Test]
    public void Only_the_adapter_namespace_uses_the_engine()
    {
        // Type-level check: every Rendering type outside FluidEngine has no field, base or interface from Fluid.
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var offenders = typeof(ThemeRenderer).Assembly.GetTypes()
            .Where(t => t.Namespace?.EndsWith(".FluidEngine", StringComparison.Ordinal) != true && !t.Name.StartsWith('<'))
            .Where(t => new[] { t.BaseType }.Concat(t.GetInterfaces()).OfType<Type>().Any(IsEngineType)
                || t.GetFields(all).Any(f => IsEngineType(f.FieldType)))
            .Select(t => t.FullName);

        Assert.That(offenders, Is.Empty);
    }
}
