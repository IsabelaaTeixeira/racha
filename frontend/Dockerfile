# Etapa 1: gera os arquivos estáticos (HTML, JS e CSS)
FROM node:26-alpine AS build

WORKDIR /app

# Dependências antes do código: o Docker reaproveita esta camada enquanto o lockfile não mudar
COPY package.json package-lock.json ./
RUN npm ci

COPY . .
RUN npm run build

# Etapa 2: o Caddy serve os estáticos e encaminha /api para a API
FROM caddy:2-alpine

RUN addgroup -S racha && adduser -S -D -H -G racha racha \
    && chown -R racha:racha /data /config

COPY Caddyfile /etc/caddy/Caddyfile
COPY --from=build /app/dist /srv

USER racha
