using System.Reflection;
using System.Runtime.CompilerServices;
using NetArchTest.Rules;
using Shelfwise.Catalog.Application.Abstractions;
using Shelfwise.Catalog.Domain.Aggregates;
using Shelfwise.Catalog.Domain.Exceptions;
using Shelfwise.Payments.Application.Ports;
using Shelfwise.Payments.Domain.ValueObjects;

namespace Shelfwise.ArchitectureTests;

public sealed class CleanArchitectureGuardTests
{
    private static readonly Assembly Domain = typeof(ProductBatch).Assembly;
    private static readonly Assembly Application = typeof(IBatchRepository).Assembly;
    private static readonly Assembly Infrastructure = typeof(Shelfwise.Catalog.Infrastructure.DependencyInjection).Assembly;

    private static readonly Assembly PaymentsDomain = typeof(Money).Assembly;
    private static readonly Assembly PaymentsApplication = typeof(IPaymentGatewayPort).Assembly;
    private static readonly Assembly PaymentsInfrastructure = typeof(Shelfwise.Payments.Infrastructure.DependencyInjection).Assembly;

    private const string PaymentsAclNamespace = "Shelfwise.Payments.Infrastructure.Acl";
    private const string PaymentsDomainExceptionsNamespace = "Shelfwise.Payments.Domain.Exceptions";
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
        var violations = FindPublicSetters(Domain);

        Assert.True(violations.Count == 0, Describe("FF-02", violations.Distinct()));
    }

    private static List<string> FindPublicSetters(Assembly domain)
    {
        var violations = new List<string>();

        var inspected = domain.GetTypes().Where(t =>
                     t.IsClass
                     && t.GetCustomAttribute<CompilerGeneratedAttribute>() is null
                     && !typeof(Exception).IsAssignableFrom(t)).ToList();

        Assert.True(inspected.Count > 0,
            $"FF-02 violated: no type was inspected in {domain.GetName().Name}; the rule would pass vacuously");

        foreach (var type in inspected)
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

        return violations;
    }

    [Fact]
    public void Domain_Exceptions_Should_Inherit_DomainException_And_Be_Sealed()
    {
        var exceptions = Domain.GetTypes()
            .Where(t => t.Namespace == DomainExceptionsNamespace
                        && t.IsClass
                        && !t.IsAbstract
                        && t.GetCustomAttribute<CompilerGeneratedAttribute>() is null)
            .ToList();

        Assert.True(exceptions.Count > 0,
            "DOMAIN-EXCEPTIONS violated: no exception type found in Catalog.Domain; the rule would pass vacuously");

        var violations = exceptions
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
        var handlers = Types.InAssembly(Application)
            .That().HaveNameMatching("(Command|Query)Handler$");

        Assert.True(handlers.GetTypes().Any(),
            "FF-03 violated: no (Command|Query)Handler type found in Catalog.Application; the rule would pass vacuously");

        var result = handlers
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

    // ---------- Payments ----------

    [Fact]
    public void FF01_Payments_Domain_Should_Not_Depend_On_Other_Layers_Or_Frameworks()
    {
        string[] forbidden =
        [
            "Shelfwise.Payments.Application",
            "Shelfwise.Payments.Infrastructure",
            "Shelfwise.Payments.Presentation",
            "Microsoft.EntityFrameworkCore",
            "Microsoft.AspNetCore",
            "System.Net.Http"
        ];

        var result = Types.InAssembly(PaymentsDomain)
            .ShouldNot().HaveDependencyOnAny(forbidden)
            .GetResult();

        AssertPasses("FF-01", result);
    }

    [Fact]
    public void FF02_Payments_Domain_Types_Should_Not_Have_Public_Setters()
    {
        var violations = FindPublicSetters(PaymentsDomain);

        Assert.True(violations.Count == 0, Describe("FF-02", violations.Distinct()));
    }

    [Fact]
    public void Payments_Domain_Exceptions_Should_Inherit_DomainException_And_Be_Sealed()
    {
        var exceptions = PaymentsDomain.GetTypes()
            .Where(t => t.Namespace == PaymentsDomainExceptionsNamespace
                        && t.IsClass
                        && !t.IsAbstract
                        && t.GetCustomAttribute<CompilerGeneratedAttribute>() is null)
            .ToList();

        Assert.True(exceptions.Count > 0,
            "DOMAIN-EXCEPTIONS violated: no exception type found in Payments.Domain; the rule would pass vacuously");

        var paymentsBase = PaymentsDomain.GetType(PaymentsDomainExceptionsNamespace + ".DomainException")!;
        var violations = exceptions
            .Where(t => !paymentsBase.IsAssignableFrom(t) || !t.IsSealed)
            .Select(t => t.Name)
            .ToList();

        Assert.True(violations.Count == 0, Describe("DOMAIN-EXCEPTIONS", violations));
    }

    [Fact]
    public void FF03_Payments_Application_Should_Not_Depend_On_Infrastructure_Or_Presentation()
    {
        string[] forbidden =
        [
            "Shelfwise.Payments.Infrastructure",
            "Shelfwise.Payments.Presentation",
            "Microsoft.EntityFrameworkCore",
            "Microsoft.AspNetCore"
        ];

        var result = Types.InAssembly(PaymentsApplication)
            .ShouldNot().HaveDependencyOnAny(forbidden)
            .GetResult();

        AssertPasses("FF-03", result);
    }

    [Fact]
    public void FF04_Payments_Acl_Types_Should_Not_Be_Public()
    {
        var selected = Types.InAssembly(PaymentsInfrastructure)
            .That().ResideInNamespaceMatching(@"^Shelfwise\.Payments\.Infrastructure\.Acl(\.|$)");

        Assert.True(selected.GetTypes().Any(),
            "FF-04 violated: no type found in Shelfwise.Payments.Infrastructure.Acl; the rule would pass vacuously");

        var result = selected.Should().NotBePublic().GetResult();

        AssertPasses("FF-04", result);
    }

    [Fact]
    public void FF04_Payments_Domain_And_Application_Should_Not_Contain_Gateway_Dtos_Or_Depend_On_Acl()
    {
        var assemblies = new[] { PaymentsDomain, PaymentsApplication };

        var leakedNames = Types.InAssemblies(assemblies)
            .That().HaveNameEndingWith("_DTO")
            .Or().HaveNameMatching("^Gateway.*Dto$")
            .GetTypes()
            .Select(t => t.Name)
            .ToList();

        Assert.True(leakedNames.Count == 0, Describe("FF-04", leakedNames));

        var result = Types.InAssemblies(assemblies)
            .ShouldNot().HaveDependencyOn(PaymentsAclNamespace)
            .GetResult();

        AssertPasses("FF-04", result);
    }

    [Fact]
    public void FF05_Payments_Should_Not_Reference_Other_Services()
    {
        string[] otherServices =
        [
            "Shelfwise.Catalog",
            "Shelfwise.Ordering",
            "Shelfwise.Pricing",
            "Shelfwise.Invoicing",
            "Shelfwise.Customers"
        ];

        var result = Types.InAssemblies([PaymentsDomain, PaymentsApplication, PaymentsInfrastructure])
            .ShouldNot().HaveDependencyOnAny(otherServices)
            .GetResult();

        AssertPasses("FF-05", result);
    }
}
