# syntax=docker/dockerfile:1
# Knowledge Vault: một image chứa API + giao diện Angular (wwwroot). Build từ thư mục gốc repo.

# ---- 1. Build giao diện web (angular.json xuất ra ../src/CleanArch.WebAPI/wwwroot) ----
FROM node:24-alpine AS web
WORKDIR /repo/web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY web/ ./
RUN npm run build

# ---- 2. Publish WebAPI ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY global.json ./
COPY src/ src/
RUN dotnet restore src/CleanArch.WebAPI/CleanArch.WebAPI.csproj
COPY --from=web /repo/src/CleanArch.WebAPI/wwwroot src/CleanArch.WebAPI/wwwroot
RUN dotnet publish src/CleanArch.WebAPI/CleanArch.WebAPI.csproj -c Release -o /app --no-restore

# ---- 3. Runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# curl cho healthcheck; các thư viện còn lại cho OCR (Tesseract/Leptonica) và render PDF (SkiaSharp).
# Gói NuGet Tesseract 5.2.0 chỉ mang binary Windows nên trên Linux phải nối symlink tới thư viện hệ thống.
RUN apt-get update \
 && apt-get install -y --no-install-recommends curl libtesseract5 liblept5 libgomp1 libfontconfig1 libfreetype6 \
 && rm -rf /var/lib/apt/lists/* \
 && mkdir -p /app/x64 \
 && ln -s "$(ls /usr/lib/*-linux-gnu/libtesseract.so.5 | head -n1)" /app/x64/libtesseract50.so \
 && ln -s "$(ls /usr/lib/*-linux-gnu/liblept.so.5 | head -n1)" /app/x64/libleptonica-1.82.0.so

# Dữ liệu OCR tiếng Việt (không nằm trong git).
ADD https://github.com/tesseract-ocr/tessdata_best/raw/main/vie.traineddata /app/tessdata/vie.traineddata

COPY --from=build /app ./

ENV ASPNETCORE_URLS=http://+:8080 \
    Ocr__TessdataPath=/app/tessdata \
    Storage__RootPath=/data/files
EXPOSE 8080
VOLUME ["/data/files"]

HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
  CMD curl -fsS http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "CleanArch.WebAPI.dll"]
