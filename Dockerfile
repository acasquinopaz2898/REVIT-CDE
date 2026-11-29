# Etapa 1: Compilación de RevitCDE.Core + RevitCDE.Server (.NET 10)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

COPY src/RevitCDE.Core/RevitCDE.Core.csproj src/RevitCDE.Core/
COPY src/RevitCDE.Server/RevitCDE.Server.csproj src/RevitCDE.Server/
RUN dotnet restore src/RevitCDE.Server/RevitCDE.Server.csproj

COPY src/RevitCDE.Core/ src/RevitCDE.Core/
COPY src/RevitCDE.Server/ src/RevitCDE.Server/
RUN dotnet publish src/RevitCDE.Server/RevitCDE.Server.csproj -c Release -o /out --no-restore

# Etapa 2: Runtime ligero listo para Railway / Render / VPS 24/7
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /out ./
# Incluir el bundle del plugin de Revit para permitir Auto-Update desde la nube
COPY plugin_bundle/ ./plugin_bundle/
# Incluir almacenamiento semilla persistente para Marcona 220, modelo 3D GLB, logo y BCF issues
COPY src/RevitCDE.Server/seed_storage/ ./seed_storage/

ENV ASPNETCORE_ENVIRONMENT=Production
ENV CdeStorage__RootPath=/data/cde_storage
ENV PORT=8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "RevitCDE.Server.dll"]
