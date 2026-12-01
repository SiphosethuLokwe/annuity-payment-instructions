using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Application.Handlers.Kafka.Consumers;
using PaymentInstructions.Application.Helpers;
using PaymentInstructions.Application.Models.Configuration;
using PaymentInstructions.Application.Service.Handlers;
using PaymentInstructions.Application.Validators.V1;

namespace PaymentInstructions.Application.Service.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ProcessingOptions>().Bind(configuration.GetSection(ProcessingOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RetryBackoffOptions>().Bind(configuration.GetSection(RetryBackoffOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<ActivationValidationOptions>().Bind(configuration.GetSection(ActivationValidationOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<KafkaTopicOptions>().Bind(configuration.GetSection(KafkaTopicOptions.SectionName)).ValidateOnStart();
        services.AddOptions<ArchiveOptions>()
            .Bind(configuration.GetSection(ArchiveOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => o.InboxRetentionIsSafe, "Archive:InboxRetention must be longer than Archive:ActivationTopicRetention.")
            .ValidateOnStart();

        services.AddValidatorsFromAssemblyContaining<AnnuityActivatedV1Validator>(ServiceLifetime.Singleton, includeInternalTypes: true);
        services.AddSingleton<RetryBackoff>();

        services.AddScoped<AnnuityActivatedHandler>();
        services.AddScoped<CreateInstructionFromInboxHandler>();
        services.AddScoped<SubmitDueInstructionsHandler>();
        services.AddScoped<ReconcileInstructionsHandler>();
        services.AddScoped<PublishOutboxHandler>();
        services.AddScoped<ArchiveFinishedMessagesHandler>();
        services.AddScoped<ResolveManualReviewHandler>();

        return services;
    }
}
