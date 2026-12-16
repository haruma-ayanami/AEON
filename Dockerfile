FROM node:24-bookworm-slim AS web
WORKDIR /src/web
RUN npm install --global pnpm@11
COPY src/web/package.json src/web/pnpm-lock.yaml src/web/pnpm-workspace.yaml ./
RUN pnpm install --frozen-lockfile
COPY src/web/ ./
RUN pnpm build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
COPY AEON.slnx ./
COPY src/backend/ src/backend/
RUN dotnet restore AEON.slnx
RUN dotnet publish src/backend/AEON.Api -c Release -o /out/api --no-restore
RUN dotnet publish src/backend/AEON.Worker -c Release -o /out/worker --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=backend /out/api .
COPY --from=web /src/web/dist /app/wwwroot
RUN mkdir -p /data/AEON/evidence /home/app/.aspnet/DataProtection-Keys \
    && chown -R "$APP_UID" /data /home/app/.aspnet \
    && chmod 700 /home/app/.aspnet/DataProtection-Keys
ENV ASPNETCORE_HTTP_PORTS=8080 Web__Root=/app/wwwroot HOME=/home/app XDG_DATA_HOME=/data
USER $APP_UID
ENTRYPOINT ["dotnet", "AEON.Api.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS worker
WORKDIR /app
COPY --from=backend /out/worker .
ENV DOTNET_ENVIRONMENT=Production
USER $APP_UID
ENTRYPOINT ["dotnet", "AEON.Worker.dll"]
