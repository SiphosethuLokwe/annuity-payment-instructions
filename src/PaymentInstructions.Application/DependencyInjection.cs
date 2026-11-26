using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaymentInstructions.Application.Activation;
using PaymentInstructions.Application.Archiving;
using PaymentInstructions.Application.Instructions;
using PaymentInstructions.Application.Options;
using PaymentInstructions.Application.Outbox;
using PaymentInstructions.Application.Retry;

namespace PaymentInstructions.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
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

        services.AddValidatorsFromAssemblyContaining<StoreActivationMessageHandler>(ServiceLifetime.Singleton, includeInternalTypes: true);
        services.AddSingleton<RetryBackoff>();

        services.AddScoped<StoreActivationMessageHandler>();
        services.AddScoped<CreateInstructionFromInboxHandler>();
        services.AddScoped<SubmitDueInstructionsHandler>();
        services.AddScoped<ReconcileInstructionsHandler>();
        services.AddScoped<PublishOutboxHandler>();
        services.AddScoped<ArchiveFinishedMessagesHandler>();

        return services;
    }
}
