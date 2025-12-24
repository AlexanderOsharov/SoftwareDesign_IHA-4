FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY ["CliClient.csproj", "."]
RUN dotnet restore "CliClient.csproj"
COPY . .
RUN dotnet publish -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/sdk:9.0
WORKDIR /app
COPY --from=build /app/publish .
RUN mkdir -p /app/settings
RUN mkdir -p /app/export
ENTRYPOINT ["dotnet", "CliClient.dll"]