FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/RateAnalyser.Api/RateAnalyser.Api.csproj src/RateAnalyser.Api/
RUN dotnet restore src/RateAnalyser.Api/RateAnalyser.Api.csproj

COPY . .
RUN dotnet publish src/RateAnalyser.Api/RateAnalyser.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

USER $APP_UID

ENTRYPOINT ["dotnet", "RateAnalyser.Api.dll"]
