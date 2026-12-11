# Build context: repository root (see docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy only the project files first, so the restore layer is cached until a dependency changes
COPY src/Services/Catalog/Shelfwise.Catalog.Domain/Shelfwise.Catalog.Domain.csproj src/Services/Catalog/Shelfwise.Catalog.Domain/
COPY src/Services/Catalog/Shelfwise.Catalog.Application/Shelfwise.Catalog.Application.csproj src/Services/Catalog/Shelfwise.Catalog.Application/
COPY src/Services/Catalog/Shelfwise.Catalog.Infrastructure/Shelfwise.Catalog.Infrastructure.csproj src/Services/Catalog/Shelfwise.Catalog.Infrastructure/
COPY src/Services/Catalog/Shelfwise.Catalog.Presentation/Shelfwise.Catalog.Presentation.csproj src/Services/Catalog/Shelfwise.Catalog.Presentation/
RUN dotnet restore src/Services/Catalog/Shelfwise.Catalog.Presentation/Shelfwise.Catalog.Presentation.csproj

COPY src/Services/Catalog/ src/Services/Catalog/
RUN dotnet publish src/Services/Catalog/Shelfwise.Catalog.Presentation/Shelfwise.Catalog.Presentation.csproj \
    -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Shelfwise.Catalog.Presentation.dll"]
