# Single-image build for hosts that run one container per service, such as Render.
# It builds the Angular desk and the ASP.NET Core API, and the API serves both on one port.
# Local development still uses compose.yaml, which builds src/Api, src/Web and src/Agent separately.

FROM node:22-alpine AS web
WORKDIR /web
COPY src/Web/package.json src/Web/package-lock.json ./
RUN npm ci
COPY src/Web/ ./
RUN npx ng build --configuration=production

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
# Extra roots for a corporate HTTPS proxy, if any .crt files are in certs/. See certs/README.md.
COPY certs/ /usr/local/share/ca-certificates/extra/
RUN update-ca-certificates
WORKDIR /src
COPY src/Api/PaPack.Api.csproj ./
RUN dotnet restore
COPY src/Api/ ./
RUN dotnet publish -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
COPY certs/ /usr/local/share/ca-certificates/extra/
RUN update-ca-certificates
# Local OCR, the backup when Gemini cannot read a scan.
RUN apt-get update \
    && apt-get install -y --no-install-recommends tesseract-ocr tesseract-ocr-eng poppler-utils \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /web/dist/web/browser ./wwwroot
COPY rules /rules
COPY samples /samples
ENV Paths__Rules=/rules \
    Paths__Samples=/samples \
    Paths__Data=/data \
    PORT=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "PaPack.Api.dll"]
