# syntax=docker/dockerfile:1
# Build context: repository root.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Eligibility.Simulator/Eligibility.Simulator.csproj src/Eligibility.Simulator/
RUN dotnet restore src/Eligibility.Simulator/Eligibility.Simulator.csproj
COPY src/Eligibility.Simulator/ src/Eligibility.Simulator/
RUN dotnet publish src/Eligibility.Simulator/Eligibility.Simulator.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Eligibility.Simulator.dll"]
