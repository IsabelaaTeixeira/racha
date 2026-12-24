# A cópia de segurança do banco: faz, confere, criptografa e manda para fora do servidor.
# A mesma imagem restaura uma cópia (ver deploy/README.md).
FROM alpine:3.23@sha256:469c9ea410b9215eaee7976ba6c0639039b444be8e5d638f7abbada189971eb2

# O cliente do Postgres precisa ser da mesma versão principal do banco (18), ou mais nova.
# O CI passa um ALPINE_REFRESH diferente a cada build, para as correções de segurança do Alpine
# entrarem mesmo com a camada em cache (o mesmo motivo do frontend/Dockerfile).
ARG ALPINE_REFRESH
RUN apk upgrade --no-cache \
    && apk add --no-cache age curl postgresql18-client \
    && addgroup -S racha && adduser -S -D -H -G racha racha \
    && mkdir /state && chown racha:racha /state

COPY lib.sh schedule.sh backup.sh restore.sh /app/
COPY entrypoint.sh /usr/local/bin/racha-backup

# A hora da última cópia que deu certo, para um reinício não perder nem repetir a do dia
VOLUME /state

USER racha
ENTRYPOINT ["racha-backup"]
CMD ["schedule"]
