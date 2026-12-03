FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Domain/DailyBudget.Domain.csproj src/Domain/
COPY src/Application/DailyBudget.Application.csproj src/Application/
COPY src/Infrastructure/DailyBudget.Infrastructure.csproj src/Infrastructure/
COPY src/Presentation/DailyBudget.Presentation.csproj src/Presentation/
RUN dotnet restore src/Presentation/DailyBudget.Presentation.csproj

COPY . .
RUN dotnet publish src/Presentation/DailyBudget.Presentation.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build --chown=app:app /app/publish .

USER app
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true \
    DOTNET_NOLOGO=true
EXPOSE 8080
ENTRYPOINT ["dotnet", "DailyBudget.Presentation.dll"]
