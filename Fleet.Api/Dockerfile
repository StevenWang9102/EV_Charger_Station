FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY EV.Charger.sln .
COPY Fleet.Api/Fleet.Api.csproj Fleet.Api/
RUN dotnet restore Fleet.Api/Fleet.Api.csproj

COPY Fleet.Api/ Fleet.Api/
COPY config/ config/
RUN dotnet publish Fleet.Api/Fleet.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /out

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_HTTP_PORTS=10000
EXPOSE 10000
ENTRYPOINT ["dotnet", "Fleet.Api.dll"]
