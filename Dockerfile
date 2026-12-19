# Build Stage (pinned .NET 9.0 SDK)
FROM mcr.microsoft.com/dotnet/sdk:9.0.203 AS build
WORKDIR /src

# Copy project files first for Docker layer caching
COPY ["PhysioClinic.csproj", "./"]
COPY ["src/Core/PhysioFlow.Domain/PhysioFlow.Domain.csproj", "src/Core/PhysioFlow.Domain/"]
COPY ["src/Core/PhysioFlow.Application/PhysioFlow.Application.csproj", "src/Core/PhysioFlow.Application/"]
COPY ["src/Infrastructure/PhysioFlow.Infrastructure/PhysioFlow.Infrastructure.csproj", "src/Infrastructure/PhysioFlow.Infrastructure/"]
RUN dotnet restore "PhysioClinic.csproj"

# Copy remaining source and publish
COPY . .
RUN dotnet publish "PhysioClinic.csproj" -c Release -o /app/publish /p:UseAppHost=false --no-restore

# Runtime Stage (pinned .NET 9.0 ASP.NET runtime, non-root user)
FROM mcr.microsoft.com/dotnet/aspnet:9.0.4 AS final
WORKDIR /app

# Create non-root writable directory for private object storage fallback
RUN mkdir -p /app/App_Data && chown -R app:app /app

COPY --from=build --chown=app:app /app/publish .

USER app

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
  CMD curl -fsS http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "PhysioClinic.dll"]
