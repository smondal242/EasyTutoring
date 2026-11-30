# Multi-stage build. One image serves the API and the built React app (same origin, one container to run).
#   docker build --target api      -t easytutoring-api .
#   docker build --target migrator -t easytutoring-migrator .

# ---- 1. React app ----
FROM docker.io/library/node:22-alpine AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

# ---- 2. .NET build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY nuget.config Directory.Build.props ./
COPY src/ src/
RUN dotnet publish src/EasyTutoring.Api -c Release -o /out/api
RUN dotnet publish src/EasyTutoring.Migrator -c Release -o /out/migrator

# ---- 3a. Migrator (one-shot job: applies EF migrations; run before each deploy) ----
FROM mcr.microsoft.com/dotnet/runtime:10.0 AS migrator
WORKDIR /app
COPY --from=build /out/migrator .
USER $APP_UID
ENTRYPOINT ["dotnet", "EasyTutoring.Migrator.dll"]

# ---- 3b. API + static web (final image) ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /out/api .
COPY --from=web /web/dist ./wwwroot
ENV ASPNETCORE_URLS=http://+:8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "EasyTutoring.Api.dll"]
