# syntax=docker/dockerfile:1.7

# ---- Build & publish ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first (cached layer): only manifests + project files
COPY Directory.Build.props Directory.Packages.props ./
COPY src/MultiAgentWorkflow.Contracts/MultiAgentWorkflow.Contracts.csproj src/MultiAgentWorkflow.Contracts/
COPY src/MultiAgentWorkflow.Agents/MultiAgentWorkflow.Agents.csproj src/MultiAgentWorkflow.Agents/
COPY src/MultiAgentWorkflow.Api/MultiAgentWorkflow.Api.csproj src/MultiAgentWorkflow.Api/
RUN dotnet restore src/MultiAgentWorkflow.Api/MultiAgentWorkflow.Api.csproj

COPY src/ src/
RUN dotnet publish src/MultiAgentWorkflow.Api/MultiAgentWorkflow.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    -p:UseAppHost=false

# ---- Runtime (chiseled: no shell, no package manager, non-root) ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS final
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_gcServer=0 \
    DOTNET_EnableDiagnostics=0

EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "MultiAgentWorkflow.Api.dll"]
