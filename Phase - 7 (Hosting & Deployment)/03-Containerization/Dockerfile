# syntax=docker/dockerfile:1
# ── Stage 1: build (full SDK, ~800 MB — never shipped) ──────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy ONLY the project file first and restore: this layer is cached until dependencies change,
# so normal code edits rebuild in seconds.
COPY AgentService.csproj .
RUN dotnet restore AgentService.csproj

COPY . .
RUN dotnet publish AgentService.csproj -c Release -o /app --no-restore

# ── Stage 2: runtime (ASP.NET runtime only, much smaller) ───────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

# Non-root user provided by the .NET images; port 8080 is the default for non-root.
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

HEALTHCHECK --interval=10s --timeout=5s --start-period=10s --retries=3 \
  CMD ["dotnet", "AgentService.dll", "--healthcheck"]

ENTRYPOINT ["dotnet", "AgentService.dll"]
