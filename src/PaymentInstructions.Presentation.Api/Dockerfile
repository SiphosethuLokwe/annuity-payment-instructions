# Build context: repository root.
#   docker build -f src/PaymentInstructions.Presentation.Api/Dockerfile -t payment-instructions-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/PaymentInstructions.Application.Authentication/PaymentInstructions.Application.Authentication.csproj src/PaymentInstructions.Application.Authentication/
COPY src/PaymentInstructions.Application.BackgroundJobs/PaymentInstructions.Application.BackgroundJobs.csproj src/PaymentInstructions.Application.BackgroundJobs/
COPY src/PaymentInstructions.Application.Constants/PaymentInstructions.Application.Constants.csproj src/PaymentInstructions.Application.Constants/
COPY src/PaymentInstructions.Application.Events/PaymentInstructions.Application.Events.csproj src/PaymentInstructions.Application.Events/
COPY src/PaymentInstructions.Application.Handlers/PaymentInstructions.Application.Handlers.csproj src/PaymentInstructions.Application.Handlers/
COPY src/PaymentInstructions.Application.Helpers/PaymentInstructions.Application.Helpers.csproj src/PaymentInstructions.Application.Helpers/
COPY src/PaymentInstructions.Application.Models/PaymentInstructions.Application.Models.csproj src/PaymentInstructions.Application.Models/
COPY src/PaymentInstructions.Application.Service/PaymentInstructions.Application.Service.csproj src/PaymentInstructions.Application.Service/
COPY src/PaymentInstructions.Application.Thirdparty.EligibilityApi/PaymentInstructions.Application.Thirdparty.EligibilityApi.csproj src/PaymentInstructions.Application.Thirdparty.EligibilityApi/
COPY src/PaymentInstructions.Application.Thirdparty.PaymentApi/PaymentInstructions.Application.Thirdparty.PaymentApi.csproj src/PaymentInstructions.Application.Thirdparty.PaymentApi/
COPY src/PaymentInstructions.Application.Validators/PaymentInstructions.Application.Validators.csproj src/PaymentInstructions.Application.Validators/
COPY src/PaymentInstructions.Domain.Entities/PaymentInstructions.Domain.Entities.csproj src/PaymentInstructions.Domain.Entities/
COPY src/PaymentInstructions.Domain.Interfaces/PaymentInstructions.Domain.Interfaces.csproj src/PaymentInstructions.Domain.Interfaces/
COPY src/PaymentInstructions.Domain.Models/PaymentInstructions.Domain.Models.csproj src/PaymentInstructions.Domain.Models/
COPY src/PaymentInstructions.Domain.Observability/PaymentInstructions.Domain.Observability.csproj src/PaymentInstructions.Domain.Observability/
COPY src/PaymentInstructions.Domain.Repository/PaymentInstructions.Domain.Repository.csproj src/PaymentInstructions.Domain.Repository/
COPY src/PaymentInstructions.Domain.UnitOfWork/PaymentInstructions.Domain.UnitOfWork.csproj src/PaymentInstructions.Domain.UnitOfWork/
COPY src/PaymentInstructions.Infrastructure.Kafka/PaymentInstructions.Infrastructure.Kafka.csproj src/PaymentInstructions.Infrastructure.Kafka/
COPY src/PaymentInstructions.Infrastructure.Observability/PaymentInstructions.Infrastructure.Observability.csproj src/PaymentInstructions.Infrastructure.Observability/
COPY src/PaymentInstructions.Infrastructure.Persistence/PaymentInstructions.Infrastructure.Persistence.csproj src/PaymentInstructions.Infrastructure.Persistence/
COPY src/PaymentInstructions.Infrastructure.Vault/PaymentInstructions.Infrastructure.Vault.csproj src/PaymentInstructions.Infrastructure.Vault/
COPY src/PaymentInstructions.Presentation.Api/PaymentInstructions.Presentation.Api.csproj src/PaymentInstructions.Presentation.Api/
RUN dotnet restore src/PaymentInstructions.Presentation.Api/PaymentInstructions.Presentation.Api.csproj

COPY src/PaymentInstructions.Application.Authentication/ src/PaymentInstructions.Application.Authentication/
COPY src/PaymentInstructions.Application.BackgroundJobs/ src/PaymentInstructions.Application.BackgroundJobs/
COPY src/PaymentInstructions.Application.Constants/ src/PaymentInstructions.Application.Constants/
COPY src/PaymentInstructions.Application.Events/ src/PaymentInstructions.Application.Events/
COPY src/PaymentInstructions.Application.Handlers/ src/PaymentInstructions.Application.Handlers/
COPY src/PaymentInstructions.Application.Helpers/ src/PaymentInstructions.Application.Helpers/
COPY src/PaymentInstructions.Application.Models/ src/PaymentInstructions.Application.Models/
COPY src/PaymentInstructions.Application.Service/ src/PaymentInstructions.Application.Service/
COPY src/PaymentInstructions.Application.Thirdparty.EligibilityApi/ src/PaymentInstructions.Application.Thirdparty.EligibilityApi/
COPY src/PaymentInstructions.Application.Thirdparty.PaymentApi/ src/PaymentInstructions.Application.Thirdparty.PaymentApi/
COPY src/PaymentInstructions.Application.Validators/ src/PaymentInstructions.Application.Validators/
COPY src/PaymentInstructions.Domain.Entities/ src/PaymentInstructions.Domain.Entities/
COPY src/PaymentInstructions.Domain.Interfaces/ src/PaymentInstructions.Domain.Interfaces/
COPY src/PaymentInstructions.Domain.Models/ src/PaymentInstructions.Domain.Models/
COPY src/PaymentInstructions.Domain.Observability/ src/PaymentInstructions.Domain.Observability/
COPY src/PaymentInstructions.Domain.Repository/ src/PaymentInstructions.Domain.Repository/
COPY src/PaymentInstructions.Domain.UnitOfWork/ src/PaymentInstructions.Domain.UnitOfWork/
COPY src/PaymentInstructions.Infrastructure.Kafka/ src/PaymentInstructions.Infrastructure.Kafka/
COPY src/PaymentInstructions.Infrastructure.Observability/ src/PaymentInstructions.Infrastructure.Observability/
COPY src/PaymentInstructions.Infrastructure.Persistence/ src/PaymentInstructions.Infrastructure.Persistence/
COPY src/PaymentInstructions.Infrastructure.Vault/ src/PaymentInstructions.Infrastructure.Vault/
COPY src/PaymentInstructions.Presentation.Api/ src/PaymentInstructions.Presentation.Api/
RUN dotnet publish src/PaymentInstructions.Presentation.Api/PaymentInstructions.Presentation.Api.csproj --configuration Release --no-restore --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "PaymentInstructions.Presentation.Api.dll"]
