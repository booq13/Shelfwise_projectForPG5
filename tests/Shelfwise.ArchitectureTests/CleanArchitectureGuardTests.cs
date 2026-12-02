using System.Reflection;
using System.Runtime.CompilerServices;
using NetArchTest.Rules;
using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Domain.Aggregates;
using Shelfwise.Catalog.Domain.Exceptions;

namespace Shelfwise.ArchitectureTests;

public sealed class CleanArchitectureGuardTests
{
    private static readonly Assembly Domain = typeof(ProductBatch).Assembly;
    private static readonly Assembly Application = typeof(IBatchRepository).Assembly;
    private static readonly Assembly Infrastructure = typeof(Shelfwise.Catalog.Infrastructure.DependencyInjection).Assembly;

    private const string DomainExceptionsNamespace = "Shelfwise.Catalog.Domain.Exceptions";

    private static string Describe(string ruleId, IEnumerable<string>? failing) =>
        $"{ruleId} violated: {string.Join(", ", failing ?? [])}";

    private static void AssertPasses(string ruleId, TestResult result) =>
        Assert.True(result.IsSuccessful, Describe(ruleId, result.FailingTypeNames));

    [Fact]
    public void FF01_Domain_Should_Not_Depend_On_Other_Layers_Or_Frameworks()
    {
        string[] forbidden =
        [
            "Shelfwise.Catalog.Application",
            "Shelfwise.Catalog.Infrastructure",
            "Shelfwise.Catalog.Presentation",
            "Microsoft.EntityFrameworkCore",
            "Microsoft.AspNetCore",
            "System.Net.Http",
            "Confluent.Kafka"
        ];

        var result = Types.InAssembly(Domain)
            .ShouldNot().HaveDependencyOnAny(forbidden)
            .GetResult();

        AssertPasses("FF-01", result);
    }

    [Fact]
    public void FF02_Domain_Types_Should_Not_Have_Public_Setters()
    {
        var violations = new List<string>();

        foreach (var type in Domain.GetTypes().Where(t =>
                     t.IsClass
                     && t.GetCustomAttribute<CompilerGeneratedAttribute>() is null
                     && !typeof(Exception).IsAssignableFrom(t)))
        {
            var isRecord = type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance) is not null;

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                var setter = property.SetMethod;
                if (setter is { IsPublic: true })
                {
                    var isInit = setter.ReturnParameter
                        .GetRequiredCustomModifiers()
                        .Contains(typeof(IsExternalInit));

                    if (!(isInit && isRecord))
                        violations.Add($"{type.Name}.{property.Name}");
                }

                if (property.PropertyType.IsGenericType
                    && property.PropertyType.GetGenericTypeDefinition() == typeof(List<>)
                    && (property.GetMethod?.IsPublic ?? false))
                {
                    violations.Add($"{type.Name}.{property.Name}");
                }
            }
        }

        Assert.True(violations.Count == 0, Describe("FF-02", violations.Distinct()));
    }

    [Fact]
    public void Domain_Exceptions_Should_Inherit_DomainException_And_Be_Sealed()
    {
        var violations = Domain.GetTypes()
            .Where(t => t.Namespace == DomainExceptionsNamespace
                        && t.IsClass
                        && !t.IsAbstract
                        && t.GetCustomAttribute<CompilerGeneratedAttribute>() is null)
            .Where(t => !typeof(DomainException).IsAssignableFrom(t) || !t.IsSealed)
            .Select(t => t.Name)
            .ToList();

        Assert.True(violations.Count == 0, Describe("DOMAIN-EXCEPTIONS", violations));
    }

    [Fact]
    public void FF03_Application_Should_Not_Depend_On_Infrastructure_Or_Presentation()
    {
        string[] forbidden =
        [
            "Shelfwise.Catalog.Infrastructure",
            "Shelfwise.Catalog.Presentation",
            "Microsoft.EntityFrameworkCore",
            "Microsoft.AspNetCore"
        ];

        var result = Types.InAssembly(Application)
            .ShouldNot().HaveDependencyOnAny(forbidden)
            .GetResult();

        AssertPasses("FF-03", result);
    }

    [Fact]
    public void FF03_Handlers_Should_Be_Internal_Sealed()
    {
        var result = Types.InAssembly(Application)
            .That().HaveNameMatching("(Command|Query)Handler$")
            .Should().NotBePublic()
            .And().BeSealed()
            .GetResult();

        AssertPasses("FF-03", result);
    }

    [Fact]
    public void Infrastructure_Repositories_DbContext_And_Acl_Should_Not_Be_Public()
    {
        var selected = Types.InAssembly(Infrastructure)
            .That().HaveNameMatching("(Repository|DbContext)$")
            .Or().ResideInNamespaceMatching(@"\.Acl(\.|$)");

        Assert.True(selected.GetTypes().Any(),
            "FF-04 violated: no Infrastructure type matched (Repository|DbContext)$ or .Acl namespace; the rule would pass vacuously");

        var result = selected.Should().NotBePublic().GetResult();

        AssertPasses("FF-04", result);
    }

    [Fact]
    public void Foreign_Gateway_Dtos_Should_Not_Leak_Into_Domain_Or_Application()
    {
        var domainAndApplication = new[] { Domain, Application };

        var leakedNames = Types.InAssemblies(domainAndApplication)
            .That().HaveNameEndingWith("_DTO")
            .Or().HaveNameMatching("^Gateway.*Dto$")
            .GetTypes()
            .Select(t => t.Name)
            .ToList();

        Assert.True(leakedNames.Count == 0, Describe("FF-04", leakedNames));

        var result = Types.InAssemblies(domainAndApplication)
            .ShouldNot().HaveDependencyOn("Shelfwise.Payments.Infrastructure.Acl")
            .GetResult();

        AssertPasses("FF-04", result);
    }

    [Fact]
    public void FF05_Catalog_Should_Not_Reference_Other_Services()
    {
        string[] otherServices =
        [
            "Shelfwise.Ordering",
            "Shelfwise.Pricing",
            "Shelfwise.Payments",
            "Shelfwise.Invoicing",
            "Shelfwise.Customers"
        ];

        var result = Types.InAssemblies([Domain, Application, Infrastructure])
            .ShouldNot().HaveDependencyOnAny(otherServices)
            .GetResult();

        AssertPasses("FF-05", result);
    }
}
