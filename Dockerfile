FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/DailyBudget.Domain/DailyBudget.Domain.csproj src/DailyBudget.Domain/
COPY src/DailyBudget.Application/DailyBudget.Application.csproj src/DailyBudget.Application/
COPY src/DailyBudget.Infrastructure/DailyBudget.Infrastructure.csproj src/DailyBudget.Infrastructure/
COPY src/DailyBudget.Api/DailyBudget.Api.csproj src/DailyBudget.Api/
RUN dotnet restore src/DailyBudget.Api/DailyBudget.Api.csproj
COPY . .
RUN dotnet publish src/DailyBudget.Api/DailyBudget.Api.csproj \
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
ENTRYPOINT ["dotnet", "DailyBudget.Api.dll"]
