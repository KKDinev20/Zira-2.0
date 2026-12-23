# Build stage: restore and publish the web app
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /source

# Shared analyzer settings that every project references (../../Zira.ruleset)
COPY Zira.ruleset stylecop.json ./

# Copy only the project files first, so package restore is cached until a dependency changes
COPY src/Zira.Common/Zira.Common.csproj src/Zira.Common/
COPY src/Zira.Data/Zira.Data.csproj src/Zira.Data/
COPY src/Zira.Services/Zira.Services.csproj src/Zira.Services/
COPY src/Zira.Presentation/Zira.Presentation.csproj src/Zira.Presentation/
RUN dotnet restore src/Zira.Presentation/Zira.Presentation.csproj

COPY src/ src/
RUN dotnet publish src/Zira.Presentation/Zira.Presentation.csproj -c Release -o /app --no-restore

# Runtime stage: only the published app on the smaller ASP.NET image
FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_URLS=http://+:8087
EXPOSE 8080

ENTRYPOINT ["dotnet", "Zira.Presentation.dll"]
