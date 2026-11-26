# Build context: repository root.
#   docker build -f src/PaymentInstructions.Migrator/Dockerfile -t payment-instructions-migrator .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/PaymentInstructions.Application.Constants/PaymentInstructions.Application.Constants.csproj src/PaymentInstructions.Application.Constants/
COPY src/PaymentInstructions.Application.Events/PaymentInstructions.Application.Events.csproj src/PaymentInstructions.Application.Events/
COPY src/PaymentInstructions.Application.Models/PaymentInstructions.Application.Models.csproj src/PaymentInstructions.Application.Models/
COPY src/PaymentInstructions.Domain.Entities/PaymentInstructions.Domain.Entities.csproj src/PaymentInstructions.Domain.Entities/
COPY src/PaymentInstructions.Domain.Models/PaymentInstructions.Domain.Models.csproj src/PaymentInstructions.Domain.Models/
COPY src/PaymentInstructions.Domain.Repository/PaymentInstructions.Domain.Repository.csproj src/PaymentInstructions.Domain.Repository/
COPY src/PaymentInstructions.Domain.UnitOfWork/PaymentInstructions.Domain.UnitOfWork.csproj src/PaymentInstructions.Domain.UnitOfWork/
COPY src/PaymentInstructions.Infrastructure.Persistence/PaymentInstructions.Infrastructure.Persistence.csproj src/PaymentInstructions.Infrastructure.Persistence/
COPY src/PaymentInstructions.Infrastructure.Vault/PaymentInstructions.Infrastructure.Vault.csproj src/PaymentInstructions.Infrastructure.Vault/
COPY src/PaymentInstructions.Migrator/PaymentInstructions.Migrator.csproj src/PaymentInstructions.Migrator/
RUN dotnet restore src/PaymentInstructions.Migrator/PaymentInstructions.Migrator.csproj

COPY src/PaymentInstructions.Application.Constants/ src/PaymentInstructions.Application.Constants/
COPY src/PaymentInstructions.Application.Events/ src/PaymentInstructions.Application.Events/
COPY src/PaymentInstructions.Application.Models/ src/PaymentInstructions.Application.Models/
COPY src/PaymentInstructions.Domain.Entities/ src/PaymentInstructions.Domain.Entities/
COPY src/PaymentInstructions.Domain.Models/ src/PaymentInstructions.Domain.Models/
COPY src/PaymentInstructions.Domain.Repository/ src/PaymentInstructions.Domain.Repository/
COPY src/PaymentInstructions.Domain.UnitOfWork/ src/PaymentInstructions.Domain.UnitOfWork/
COPY src/PaymentInstructions.Infrastructure.Persistence/ src/PaymentInstructions.Infrastructure.Persistence/
COPY src/PaymentInstructions.Infrastructure.Vault/ src/PaymentInstructions.Infrastructure.Vault/
COPY src/PaymentInstructions.Migrator/ src/PaymentInstructions.Migrator/
RUN dotnet publish src/PaymentInstructions.Migrator/PaymentInstructions.Migrator.csproj --configuration Release --no-restore --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "PaymentInstructions.Migrator.dll"]
