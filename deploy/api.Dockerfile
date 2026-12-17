FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:2a660309f71c98a08ed4f643fa97af262918c1ceb692121c05b08ad9b5e36e01 AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN dotnet publish src/Api/Api.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:5cc5fe85eb117efd296c76547c44d24ff2aea1e90000a881f0a1c15748efda60
WORKDIR /app
COPY --from=build /app .
COPY --chmod=0755 deploy/api-entrypoint.sh /usr/local/bin/api-entrypoint
# Damit ein neues Volume dem Benutzer der Anwendung gehört.
RUN mkdir -p /var/lib/app/keys && chown $APP_UID /var/lib/app/keys
USER $APP_UID
ENV ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_HTTP_PORTS="8080;8081" Health__Port=8081
ENTRYPOINT ["api-entrypoint"]
