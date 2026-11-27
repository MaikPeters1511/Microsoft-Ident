FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:2794448a07118a6eaf00f29ab5d2bf44928517ce5ff86505a63a69230374f599 AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN dotnet publish src/Api/Api.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:ca396ece3f2a2e62c7a03f1d7d710b8bc7e8c9dea5597d091178d9f5bfca13f0
WORKDIR /app
COPY --from=build /app .
COPY --chmod=0755 deploy/api-entrypoint.sh /usr/local/bin/api-entrypoint
# Damit ein neues Volume dem Benutzer der Anwendung gehört.
RUN mkdir -p /var/lib/app/keys && chown $APP_UID /var/lib/app/keys
USER $APP_UID
ENV ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_HTTP_PORTS="8080;8081" Health__Port=8081
ENTRYPOINT ["api-entrypoint"]
