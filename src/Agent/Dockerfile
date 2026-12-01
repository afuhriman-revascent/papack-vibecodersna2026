FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Trust extra roots from certs/ (corporate HTTPS proxies). No-op when the folder has no .crt files.
COPY --from=certs . /usr/local/share/ca-certificates/extra/
RUN update-ca-certificates
COPY PaPack.Agent.csproj .
RUN dotnet restore
COPY . .
RUN dotnet publish -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "PaPack.Agent.dll"]
