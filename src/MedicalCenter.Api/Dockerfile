# syntax=docker/dockerfile:1
# Build context: repository root.
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/MedicalCenter.Domain/MedicalCenter.Domain.csproj src/MedicalCenter.Domain/
COPY src/MedicalCenter.Application/MedicalCenter.Application.csproj src/MedicalCenter.Application/
COPY src/MedicalCenter.Infrastructure/MedicalCenter.Infrastructure.csproj src/MedicalCenter.Infrastructure/
COPY src/MedicalCenter.Api/MedicalCenter.Api.csproj src/MedicalCenter.Api/
RUN dotnet restore src/MedicalCenter.Api/MedicalCenter.Api.csproj
COPY src/ src/
RUN dotnet publish src/MedicalCenter.Api/MedicalCenter.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "MedicalCenter.Api.dll"]
