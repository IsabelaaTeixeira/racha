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

# A imagem do Caddy pode demorar a ser refeita quando o Alpine corrige uma falha de
# segurança; por isso os pacotes do Alpine são atualizados na hora de montar a imagem.
# O cache do Docker no CI reaproveitaria esta camada enquanto a imagem do Caddy não mudasse,
# e o apk upgrade não rodaria de novo: o CI passa um ALPINE_REFRESH diferente a cada build,
# o que obriga o Docker a refazer daqui para baixo.
ARG ALPINE_REFRESH
RUN apk upgrade --no-cache \
    && addgroup -S racha && adduser -S -D -H -G racha racha \
    && chown -R racha:racha /data /config

COPY Caddyfile /etc/caddy/Caddyfile
COPY --from=build /app/dist /srv

USER racha
