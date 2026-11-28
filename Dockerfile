# Imagem única: a API .NET serve o front compilado (wwwroot) e os dados sintéticos/de mercado.
# Build:  docker build -t juro-abusivo .
# Rodar:  docker run -p 8080:8080 juro-abusivo   →  http://localhost:8080

# ---- front ----
FROM node:22-alpine AS front
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

# ---- API ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src/backend
COPY backend/ ./
RUN dotnet publish src/JuroAbusivo.Api -c Release -o /out --nologo

# ---- final ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Mesmo desenho de pastas do repositório: os caminhos relativos do appsettings ("../../../dados/...")
# continuam valendo sem sobrescrever nada.
WORKDIR /app/backend/src/JuroAbusivo.Api
COPY --from=api /out ./
COPY --from=front /src/frontend/dist ./wwwroot
COPY dados/sinteticos/gabarito /app/dados/sinteticos/gabarito
COPY dados/sinteticos/faturas/gabarito /app/dados/sinteticos/faturas/gabarito
COPY dados/sinteticos/referencias_mercado.json /app/dados/sinteticos/
COPY dados/mercado /app/dados/mercado
RUN mkdir -p /app/dados/cache && chown -R app:app /app/dados

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "JuroAbusivo.Api.dll"]
