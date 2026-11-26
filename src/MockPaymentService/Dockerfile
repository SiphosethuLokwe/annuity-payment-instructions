# Build context: repository root.
#   docker build -f src/MockPaymentService/Dockerfile -t mock-payment-service .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/MockPaymentService/MockPaymentService.csproj src/MockPaymentService/
RUN dotnet restore src/MockPaymentService/MockPaymentService.csproj

COPY src/MockPaymentService/ src/MockPaymentService/
RUN dotnet publish src/MockPaymentService/MockPaymentService.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "MockPaymentService.dll"]
