FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY EV.Charger.sln .
COPY Fleet.Web/Fleet.Web.csproj Fleet.Web/
RUN dotnet restore Fleet.Web/Fleet.Web.csproj

COPY Fleet.Web/ Fleet.Web/
RUN dotnet publish Fleet.Web/Fleet.Web.csproj \
    --configuration Release \
    --no-restore \
    --output /out

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_HTTP_PORTS=10000
ENV FleetApi=https://ev-charger-api.onrender.com
EXPOSE 10000
ENTRYPOINT ["dotnet", "Fleet.Web.dll"]
