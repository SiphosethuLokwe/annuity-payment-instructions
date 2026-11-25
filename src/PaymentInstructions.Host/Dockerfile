# Build context: repository root.
#   docker build -f src/PaymentInstructions.Host/Dockerfile -t payment-instructions-host .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/PaymentInstructions.Domain/PaymentInstructions.Domain.csproj src/PaymentInstructions.Domain/
COPY src/PaymentInstructions.Application/PaymentInstructions.Application.csproj src/PaymentInstructions.Application/
COPY src/PaymentInstructions.Infrastructure/PaymentInstructions.Infrastructure.csproj src/PaymentInstructions.Infrastructure/
COPY src/PaymentInstructions.Host/PaymentInstructions.Host.csproj src/PaymentInstructions.Host/
RUN dotnet restore src/PaymentInstructions.Host/PaymentInstructions.Host.csproj

COPY src/PaymentInstructions.Domain/ src/PaymentInstructions.Domain/
COPY src/PaymentInstructions.Application/ src/PaymentInstructions.Application/
COPY src/PaymentInstructions.Infrastructure/ src/PaymentInstructions.Infrastructure/
COPY src/PaymentInstructions.Host/ src/PaymentInstructions.Host/
RUN dotnet publish src/PaymentInstructions.Host/PaymentInstructions.Host.csproj --configuration Release --no-restore --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "PaymentInstructions.Host.dll"]
