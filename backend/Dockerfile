# Build Stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

# Copy project files (API + referenced libraries only — avoids missing test project in Docker context)
COPY src/BahaGuard.Domain/BahaGuard.Domain.csproj src/BahaGuard.Domain/
COPY src/BahaGuard.Application/BahaGuard.Application.csproj src/BahaGuard.Application/
COPY src/BahaGuard.Infrastructure/BahaGuard.Infrastructure.csproj src/BahaGuard.Infrastructure/
COPY src/BahaGuard.Api/BahaGuard.Api.csproj src/BahaGuard.Api/

# Restore dependencies for API project graph
RUN dotnet restore src/BahaGuard.Api/BahaGuard.Api.csproj

# Copy the rest of the source code
COPY src/ src/

# Publish Api project
WORKDIR /app/src/BahaGuard.Api
RUN dotnet publish BahaGuard.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# Runtime Stage (Non-Root Hardened)
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

COPY --from=build /app/publish .

# Prepare persisted image uploads folder owned by built-in non-root 'app' user
RUN mkdir -p /app/uploads/reports && chown -R app:app /app/uploads

USER app

ENTRYPOINT ["dotnet", "BahaGuard.Api.dll"]
