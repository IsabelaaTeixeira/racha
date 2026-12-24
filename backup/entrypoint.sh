#!/bin/sh
# racha-backup schedule            a cópia de todo dia, às 3h (é o que o container faz sozinho)
# racha-backup backup              uma cópia agora
# racha-backup restore             restaura a cópia mais nova
# racha-backup restore --list      lista as cópias
# racha-backup restore <arquivo>   restaura uma cópia da lista
set -eu

command=${1:-}
case "$command" in
schedule | backup | restore)
    shift
    exec sh "/app/$command.sh" "$@"
    ;;
*)
    sed -n '2,6s/^# //p' "$0" >&2
    exit 64
    ;;
esac
