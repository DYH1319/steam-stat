# Steam Stat 自建服务端镜像。在后端仓根目录构建：
#   docker build -f packaging/server/Dockerfile -t steam-stat-server .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY backend/src/ backend/src/
RUN dotnet publish backend/src/SteamStat.Server -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
ENV STEAM_STAT_SERVER_DATA=/data \
    STEAM_STAT_SERVER_URLS=http://0.0.0.0:8787
RUN mkdir /data && chown app:app /data && chmod 0700 /data
WORKDIR /app
COPY --from=build /app .
USER app
VOLUME /data
EXPOSE 8787
ENTRYPOINT ["dotnet", "SteamStat.Server.dll"]
