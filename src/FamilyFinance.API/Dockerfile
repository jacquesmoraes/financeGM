FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY FamilyFinance.sln ./
COPY src/FamilyFinance.Core/FamilyFinance.Core.csproj src/FamilyFinance.Core/
COPY src/FamilyFinance.Application/FamilyFinance.Application.csproj src/FamilyFinance.Application/
COPY src/FamilyFinance.Infrastructure/FamilyFinance.Infrastructure.csproj src/FamilyFinance.Infrastructure/
COPY src/FamilyFinance.API/FamilyFinance.API.csproj src/FamilyFinance.API/
RUN dotnet restore src/FamilyFinance.API/FamilyFinance.API.csproj
COPY src/ src/
RUN dotnet publish src/FamilyFinance.API/FamilyFinance.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl ca-certificates gnupg \
    && install -d /usr/share/postgresql-common/pgdg \
    && curl -fsSL https://www.postgresql.org/media/keys/ACCC4CF8.asc -o /usr/share/postgresql-common/pgdg/apt.postgresql.org.asc \
    && echo "deb [signed-by=/usr/share/postgresql-common/pgdg/apt.postgresql.org.asc] https://apt.postgresql.org/pub/repos/apt noble-pgdg main" > /etc/apt/sources.list.d/pgdg.list \
    && apt-get update \
    && apt-get install -y --no-install-recommends postgresql-client-17 \
    && apt-get purge -y curl gnupg \
    && apt-get autoremove -y \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
RUN mkdir -p /data/files/current /data/backups/emergency \
    && chown -R ${APP_UID:-0}:${APP_UID:-0} /data
USER ${APP_UID:-0}
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "FamilyFinance.API.dll"]
