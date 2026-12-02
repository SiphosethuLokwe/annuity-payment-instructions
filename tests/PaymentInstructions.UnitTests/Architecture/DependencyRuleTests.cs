using System.Reflection;

namespace PaymentInstructions.UnitTests.Architecture;

/// <summary>The layer rules of the TFG-style layout: Domain ← Application ← Infrastructure ← Presentation.</summary>
public sealed class DependencyRuleTests
{
    private const string Prefix = "PaymentInstructions.";

    private static readonly string[] DomainProjects =
    [
        "Domain.Entities", "Domain.Interfaces", "Domain.Models", "Domain.Observability", "Domain.Repository", "Domain.UnitOfWork",
    ];

    private static readonly string[] ApplicationProjects =
    [
        "Application.Authentication", "Application.BackgroundJobs", "Application.Constants", "Application.Events",
        "Application.Handlers", "Application.Helpers", "Application.Models", "Application.Service",
        "Application.Thirdparty.EligibilityApi", "Application.Thirdparty.PaymentApi", "Application.Validators",
    ];

    private static readonly string[] InfrastructureProjects =
    [
        "Infrastructure.Kafka", "Infrastructure.Observability", "Infrastructure.Persistence", "Infrastructure.Vault",
    ];

    public static TheoryData<string> Domain => [.. DomainProjects];

    public static TheoryData<string> Application => [.. ApplicationProjects];

    public static TheoryData<string> Infrastructure => [.. InfrastructureProjects];

    public static TheoryData<string> All => [.. DomainProjects, .. ApplicationProjects, .. InfrastructureProjects, "Presentation.Api"];

    [Theory]
    [MemberData(nameof(Domain))]
    public void Domain_ReferencesOnlyTheBaseClassLibraryAndOtherDomainProjects(string project)
    {
        foreach (string reference in ReferencesOf(project))
        {
            bool allowed = reference.StartsWith("System", StringComparison.Ordinal)
                || reference == "netstandard"
                || reference.StartsWith(Prefix + "Domain.", StringComparison.Ordinal);
            Assert.True(allowed, $"{project} references {reference}");
        }
    }

    [Theory]
    [MemberData(nameof(Application))]
    public void Application_DoesNotReferenceInfrastructureOrPresentation(string project)
    {
        string[] references = ReferencesOf(project);

        Assert.DoesNotContain(references, name => name.StartsWith(Prefix + "Infrastructure.", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith(Prefix + "Presentation.", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Confluent", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Infrastructure))]
    public void Infrastructure_DoesNotReferencePresentation(string project)
    {
        Assert.DoesNotContain(ReferencesOf(project), name => name.StartsWith(Prefix + "Presentation.", StringComparison.Ordinal));
    }

    /// <summary>
    /// No project may use MediatR or FluentAssertions, whose newer versions need a paid commercial licence.
    /// </summary>
    [Theory]
    [MemberData(nameof(All))]
    public void NoProject_ReferencesCommercialLicencePackages(string project)
    {
        string[] references = ReferencesOf(project);

        Assert.DoesNotContain("MediatR", references);
        Assert.DoesNotContain("FluentAssertions", references);
    }

    /// <summary>
    /// The names of the assemblies a project references, read from the compiled assembly.
    /// </summary>
    private static string[] ReferencesOf(string project) =>
        [.. Assembly.Load(Prefix + project).GetReferencedAssemblies().Select(a => a.Name!)];
}
