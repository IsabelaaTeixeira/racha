# A cópia de segurança do banco: faz, confere, criptografa e manda para fora do servidor.
# A mesma imagem restaura uma cópia (ver deploy/README.md).
# O build parte da raiz do repositório: docker build -f backup/Dockerfile .
FROM alpine:3.23@sha256:469c9ea410b9215eaee7976ba6c0639039b444be8e5d638f7abbada189971eb2

# O cliente do Postgres precisa ser da mesma versão principal do banco (18), ou mais nova.
# O CI passa um ALPINE_REFRESH diferente a cada build, para as correções de segurança do Alpine
# entrarem mesmo com a camada em cache (o mesmo motivo do frontend/Dockerfile).
ARG ALPINE_REFRESH
RUN apk upgrade --no-cache \
    && apk add --no-cache age curl postgresql18-client \
    && addgroup -S racha && adduser -S -D -H -G racha racha \
    && mkdir /state && chown racha:racha /state

COPY backup/lib.sh backup/schedule.sh backup/backup.sh backup/restore.sh /app/
COPY backup/entrypoint.sh /usr/local/bin/racha-backup

# O compose de produção daquele commit. O servidor o lê daqui (racha-deploy, em
# deploy/server/setup.sh): assim, a chave de deploy só escolhe um commit já publicado, e não
# consegue mandar um compose qualquer, que valeria por acesso total ao servidor.
COPY deploy/docker-compose.yml /deploy/docker-compose.yml

# A hora da última cópia que deu certo, para um reinício não perder nem repetir a do dia
VOLUME /state

USER racha
ENTRYPOINT ["racha-backup"]
CMD ["schedule"]
