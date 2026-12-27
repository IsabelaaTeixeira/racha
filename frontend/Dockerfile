# Etapa 1: gera os arquivos estáticos (HTML, JS e CSS)
FROM node:26.15.1-alpine@sha256:5f34ae846dc28d3666d2929d94301a3cf79ca946c36f467525ee869dfb171e33 AS build

WORKDIR /app

# Dependências antes do código: o Docker reaproveita esta camada enquanto o lockfile não mudar
COPY package.json package-lock.json ./
RUN npm ci

COPY . .
RUN npm run build

# Etapa 2: compila o Caddy (ver caddy/main.go). A versão do Go define a biblioteca padrão que
# vai dentro do binário, por isso a imagem fica fixada pelo digest, e o Dependabot a atualiza
FROM golang:1.27.5-alpine@sha256:8a75a689dd0c842764e6df05ff6d8a06fd2c2824f3668352f747bef28e6b39fa AS caddy

WORKDIR /src

# Baixa as bibliotecas do go.mod e confere cada uma com o hash do go.sum
COPY caddy/go.mod caddy/go.sum ./
RUN go mod download

# Como os binários oficiais do Caddy: estático, sem os caminhos da máquina e sem símbolos de
# depuração. O build falha se o go.mod precisar de qualquer mudança (-mod=readonly é o padrão)
COPY caddy/main.go ./
RUN CGO_ENABLED=0 go build -trimpath -ldflags="-s -w" -o /caddy .

# Etapa 3: o Caddy serve os estáticos e encaminha /api para a API
FROM caddy:2.11.9-alpine@sha256:003a97808e781aa9f7e75cc2f43d34d461099031faf5e20faefb9f61126836f0

# O binário compilado na etapa 2 fica no lugar do oficial
COPY --from=caddy /caddy /usr/bin/caddy

# A imagem do Caddy pode demorar a ser refeita quando o Alpine corrige uma falha de
# segurança; por isso os pacotes do Alpine são atualizados na hora de montar a imagem.
# O cache do Docker no CI reaproveitaria esta camada enquanto a imagem do Caddy não mudasse,
# e o apk upgrade não rodaria de novo: o CI passa um ALPINE_REFRESH diferente a cada build,
# o que obriga o Docker a refazer daqui para baixo.
# O setcap dá ao binário a mesma permissão do oficial (abrir as portas 80 e 443 sem ser root).
# As pastas dos registros de acesso (ver o Caddyfile) já nascem do usuário do Caddy: o volume
# vazio montado em cima herda o dono. A do mascarado pode ser lida pela API; a do completo, não.
ARG ALPINE_REFRESH
RUN apk upgrade --no-cache \
    && setcap cap_net_bind_service=p /usr/bin/caddy \
    && addgroup -S racha && adduser -S -D -H -G racha racha \
    && mkdir -p /logs/completo /logs/mascarado \
    && chown -R racha:racha /data /config /logs \
    && chmod 700 /logs/completo && chmod 755 /logs/mascarado

COPY Caddyfile /etc/caddy/Caddyfile
COPY --from=build /app/dist /srv

USER racha
