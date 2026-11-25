using System.Reflection;
using PaymentInstructions.Application.Abstractions;
using PaymentInstructions.Domain.PaymentInstructions;

namespace PaymentInstructions.Application.Tests.Architecture;

public sealed class DependencyRuleTests
{
    private static readonly Assembly Domain = typeof(PaymentInstruction).Assembly;
    private static readonly Assembly Application = typeof(IUnitOfWork).Assembly;

    [Fact]
    public void Domain_ReferencesOnlyTheBaseClassLibrary()
    {
        string[] references = [.. Domain.GetReferencedAssemblies().Select(a => a.Name!)];

        Assert.All(references, name => Assert.True(name.StartsWith("System", StringComparison.Ordinal) || name == "netstandard", name));
    }

    [Fact]
    public void Application_DoesNotReferenceInfrastructure()
    {
        string[] references = [.. Application.GetReferencedAssemblies().Select(a => a.Name!)];

        Assert.DoesNotContain(references, name => name.Contains("Infrastructure", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Confluent", StringComparison.Ordinal));
    }

    [Fact]
    public void Solution_DoesNotReferenceCommercialLicencePackages()
    {
        string[] references = [.. Domain.GetReferencedAssemblies().Concat(Application.GetReferencedAssemblies()).Select(a => a.Name!)];

        Assert.DoesNotContain("MediatR", references);
        Assert.DoesNotContain("FluentAssertions", references);
    }
}
