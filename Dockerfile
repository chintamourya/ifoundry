FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/RateAnalyser.Api/RateAnalyser.Api.csproj src/RateAnalyser.Api/
RUN dotnet restore src/RateAnalyser.Api/RateAnalyser.Api.csproj

COPY . .

RUN dotnet publish src/RateAnalyser.Api/RateAnalyser.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    -p:InvariantGlobalization=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
ENV ASPNETCORE_URLS=http://+:8000

EXPOSE 8000

USER $APP_UID

ENTRYPOINT ["dotnet", "RateAnalyser.Api.dll"]
