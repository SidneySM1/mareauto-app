# ── A IMAGEM DA API DO MARÉ AUTO ───────────────────────────────────────────────
# Padrão do Assinko: lista explícita de .csproj (cacheia o restore) e cópia só
# das pastas dos projetos. Contexto de build = raiz do repositório.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/backend/MareAuto.Host/MareAuto.Host.csproj MareAuto.Host/
COPY src/backend/MareAuto.API/MareAuto.API.csproj MareAuto.API/
COPY src/backend/MareAuto.Domain/MareAuto.Domain.csproj MareAuto.Domain/
COPY src/backend/MareAuto.Infrastructure/MareAuto.Infrastructure.csproj MareAuto.Infrastructure/
RUN dotnet restore MareAuto.Host/MareAuto.Host.csproj

COPY src/backend/MareAuto.Host/ MareAuto.Host/
COPY src/backend/MareAuto.API/ MareAuto.API/
COPY src/backend/MareAuto.Domain/ MareAuto.Domain/
COPY src/backend/MareAuto.Infrastructure/ MareAuto.Infrastructure/

RUN dotnet publish MareAuto.Host/MareAuto.Host.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
# libgssapi: o Npgsql tenta GSS antes de cair para SSL; sem a lib loga erro em
# toda conexão. wget: o healthcheck do compose usa.
#
# ffmpeg: converte o vídeo que a oficina sobe para mp4/H.264/720p (`VideoWorker`).
# Entra na imagem porque é a única forma de normalizar o `.mov`/HEVC que o iPhone
# grava por padrão — o Chrome do Android não o reproduz — e de encolher 50 MB de
# 1080p num produto cujo armazenamento é o volume de UMA máquina. Pesa ~80 MB na
# imagem; sem ele o `VideoWorker` dorme e o vídeo original continua servível.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 wget ffmpeg \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
RUN mkdir -p /app/logs /app/storage
EXPOSE 8080
ENTRYPOINT ["dotnet", "MareAuto.Host.dll"]
