using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PaymentInstructions.Application.BackgroundJobs.Extensions;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Domain.Observability.Metrics;

namespace PaymentInstructions.UnitTests.Application.BackgroundJobs.Extensions;

public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddBackgroundJobs_OnlyListOfKnownWorkers_BindsIt()
    {
        using ServiceProvider provider = Build(WorkerNames.InstructionCreator, WorkerNames.ActivationConsumer);

        WorkerOptions options = provider.GetRequiredService<IOptions<WorkerOptions>>().Value;

        Assert.Equal([WorkerNames.InstructionCreator, WorkerNames.ActivationConsumer], options.Only);
    }

    [Fact]
    public void AddBackgroundJobs_OnlyListWithAnUnknownName_FailsValidation()
    {
        using ServiceProvider provider = Build("instruction-submiter");

        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<WorkerOptions>>().Value);

        Assert.Contains(exception.Failures, f => f.StartsWith("Workers:Only may only name these workers:", StringComparison.Ordinal));
    }

    private static ServiceProvider Build(params string[] only)
    {
        Dictionary<string, string?> settings = [];
        for (int i = 0; i < only.Length; i++)
        {
            settings[$"Workers:Only:{i}"] = only[i];
        }

        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        ServiceCollection services = new();
        services.AddBackgroundJobs(configuration);
        return services.BuildServiceProvider();
    }
}
