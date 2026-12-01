FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Trust extra roots from certs/ (corporate HTTPS proxies). No-op when the folder has no .crt files.
COPY --from=certs . /usr/local/share/ca-certificates/extra/
RUN update-ca-certificates
COPY PaPack.Api.csproj .
RUN dotnet restore
COPY . .
RUN dotnet publish -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# The API calls Gemini, TypeSafe and the hackathon server at run time, so it needs the same roots.
COPY --from=certs . /usr/local/share/ca-certificates/extra/
RUN update-ca-certificates
# Local OCR, the backup when Gemini cannot read a scan: tesseract reads page images, poppler-utils renders PDF pages.
RUN apt-get update \
    && apt-get install -y --no-install-recommends tesseract-ocr tesseract-ocr-eng poppler-utils \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "PaPack.Api.dll"]
