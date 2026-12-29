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
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "FamilyFinance.API.dll"]
