#!/usr/bin/env bash
# MySQL solo para pruebas, en memoria (IT-593). Aparte del de desarrollo (mysql-refac): sus datos se pierden al detenerlo,
# que es lo que se quiere. Usa la misma clave de root que la cadena de ~/.config/plataforma/mysql-pruebas.env, sin mostrarla.
# Uso: mysql-pruebas.sh [detener]. Mientras esté arriba, probar.sh lo usa solo.
set -eu
if [ "${1:-}" = detener ]; then docker rm -f mysql-pruebas >/dev/null; echo detenido; exit 0; fi
if [ -n "$(docker ps -q -f name='^mysql-pruebas$')" ]; then echo "ya está arriba"; exit 0; fi
docker rm mysql-pruebas >/dev/null 2>&1 || true
. "$HOME/.config/plataforma/mysql-pruebas.env"
MYSQL_ROOT_PASSWORD="$(printf '%s' "$PLATAFORMA_MYSQL_PRUEBAS" | tr ';' '\n' | grep -iE '^ *(password|pwd) *=' | head -1 | cut -d= -f2-)"
export MYSQL_ROOT_PASSWORD
docker run -d --name mysql-pruebas -p 127.0.0.1:3307:3306 -e MYSQL_ROOT_PASSWORD --tmpfs /var/lib/mysql:rw,size=3g mysql:8.4 \
  --skip-log-bin --innodb-doublewrite=OFF --innodb-flush-log-at-trx-commit=0 --innodb-flush-method=nosync \
  --performance-schema-accounts-size=0 --performance-schema-users-size=0 --performance-schema-hosts-size=0 \
  --innodb-buffer-pool-size=256M --max-connections=1000 >/dev/null
limite=$(( $(date +%s) + 120 ))
until docker exec mysql-pruebas sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysql -uroot -h127.0.0.1 -N -e "select 1"' >/dev/null 2>&1; do
  if [ "$(date +%s)" -ge "$limite" ]; then echo "No respondió en 120 s; revisa 'docker logs mysql-pruebas'." >&2; exit 1; fi
  sleep 2
done
echo "arriba en 127.0.0.1:3307"
